using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Padel;
using Asistente.Api.Panel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asistente.Tests;

/// <summary>P-08: jugadores y preferencias por API. Editar preferencias no toca el consentimiento.</summary>
[Collection("postgres")]
public class PadelJugadoresTests(PostgresFixture postgres) : IDisposable
{
    private class NegocioFijo : INegocioActual
    {
        public Task<Guid?> ObtenerNegocioId(HttpContext http, CancellationToken ct) => Task.FromResult<Guid?>(AppDbContext.ClubId);
    }

    private readonly List<WebApplicationFactory<Program>> _fabricas = [];

    public void Dispose() { foreach (var f in _fabricas) f.Dispose(); }

    private HttpClient Cliente(bool conLogin = true)
    {
        var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Db", postgres.ConnectionString);
            b.UseSetting("WhatsApp:Modo", "simulado");
            b.ConfigureServices(s =>
            {
                s.Remove(s.Single(d => d.ImplementationType == typeof(ProcesadorMensajes)));
                if (conLogin) s.AddSingleton<INegocioActual>(new NegocioFijo());
            });
        });
        _fabricas.Add(f);
        return f.CreateClient();
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    /// <summary>Jugador propio de la prueba, para no tocar los de los datos de prueba.</summary>
    private async Task<Contacto> CrearJugador(bool acepta, bool baja = false)
    {
        var c = new Contacto
        {
            Id = Guid.NewGuid(), NegocioId = AppDbContext.ClubId, Telefono = "5491100099" + Random.Shared.Next(100, 999),
            Nombre = "Jugador Editable", AceptaAvisos = acepta, AceptaAvisosEn = acepta ? DateTime.UtcNow : null,
            BajaEn = baja ? DateTime.UtcNow : null, CreadoEn = DateTime.UtcNow
        };
        await using var db = postgres.CrearContexto();
        db.Contactos.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    private async Task Borrar(params Guid[] ids)
    {
        await using var db = postgres.CrearContexto();
        await db.Contactos.Where(c => ids.Contains(c.Id)).ExecuteDeleteAsync();
    }

    private static object Franjas(params (int dia, string desde, string hasta)[] f) =>
        new { franjas = f.Select(x => new { x.dia, x.desde, x.hasta }) };

    [Fact]
    public async Task Sin_login_los_endpoints_responden_401()
    {
        var http = Cliente(conLogin: false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/padel/jugadores")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await http.PutAsJsonAsync($"/api/padel/jugadores/{DatosPruebaPadel.IdJugador(1)}/preferencias", Franjas())).StatusCode);
    }

    [Fact]
    public async Task Lista_los_jugadores_con_preferencias_y_consentimiento()
    {
        var r = await Cliente().GetAsync("/api/padel/jugadores");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var lista = (await Json(r)).EnumerateArray().ToList();
        Assert.True(lista.Count >= 10);
        var j1 = lista.Single(j => j.GetProperty("id").GetGuid() == DatosPruebaPadel.IdJugador(1));
        Assert.True(j1.GetProperty("aceptaAvisos").GetBoolean());
        Assert.True(j1.GetProperty("recibeAvisos").GetBoolean());
        Assert.Equal(JsonValueKind.Null, j1.GetProperty("bajaEn").ValueKind);
        var lunes = j1.GetProperty("preferencias").EnumerateArray().Single(p => p.GetProperty("dia").GetInt32() == 1);
        Assert.Equal("19:00", lunes.GetProperty("desde").GetString());
        Assert.Equal("22:00", lunes.GetProperty("hasta").GetString());
    }

    [Fact]
    public async Task Lista_solo_los_jugadores_del_negocio_del_usuario()
    {
        var otro = new Negocio { Id = Guid.NewGuid(), Nombre = "Otro Club", Tipo = "padel", WaPhoneNumberId = "100000000000888", CreadoEn = DateTime.UtcNow };
        var ajeno = new Contacto { Id = Guid.NewGuid(), NegocioId = otro.Id, Telefono = "5491100077777", Nombre = "Ajeno", CreadoEn = DateTime.UtcNow };
        await using (var db = postgres.CrearContexto())
        {
            db.Negocios.Add(otro);
            db.Contactos.Add(ajeno);
            await db.SaveChangesAsync();
        }

        var lista = (await Json(await Cliente().GetAsync("/api/padel/jugadores"))).EnumerateArray();

        Assert.DoesNotContain(lista, j => j.GetProperty("id").GetGuid() == ajeno.Id);
        await using var db2 = postgres.CrearContexto();
        await db2.Negocios.Where(n => n.Id == otro.Id).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task Edita_las_preferencias_y_reemplaza_las_anteriores_sin_tocar_el_consentimiento()
    {
        var jugador = await CrearJugador(acepta: true);
        var http = Cliente();
        try
        {
            var r1 = await http.PutAsJsonAsync($"/api/padel/jugadores/{jugador.Id}/preferencias", Franjas((2, "18:00", "20:00"), (6, "10:00", "12:30")));
            var r2 = await http.PutAsJsonAsync($"/api/padel/jugadores/{jugador.Id}/preferencias", Franjas((3, "21:00", "23:00")));

            Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
            Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
            await using var db = postgres.CrearContexto();
            var prefs = await db.Preferencias.Where(p => p.ContactoId == jugador.Id).ToListAsync();
            var unica = Assert.Single(prefs);
            Assert.Equal((short)3, unica.DiaSemana);
            Assert.Equal(new TimeOnly(21, 0), unica.HoraDesde);
            var c = await db.Contactos.SingleAsync(x => x.Id == jugador.Id);
            Assert.True(c.AceptaAvisos);
            Assert.Null(c.BajaEn);
        }
        finally { await Borrar(jugador.Id); }
    }

    [Fact]
    public async Task Una_lista_vacia_borra_las_preferencias()
    {
        var jugador = await CrearJugador(acepta: true);
        var http = Cliente();
        try
        {
            await http.PutAsJsonAsync($"/api/padel/jugadores/{jugador.Id}/preferencias", Franjas((1, "19:00", "21:00")));

            var r = await http.PutAsJsonAsync($"/api/padel/jugadores/{jugador.Id}/preferencias", Franjas());

            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            await using var db = postgres.CrearContexto();
            Assert.Equal(0, await db.Preferencias.CountAsync(p => p.ContactoId == jugador.Id));
        }
        finally { await Borrar(jugador.Id); }
    }

    [Fact]
    public async Task Editar_preferencias_no_da_consentimiento_ni_levanta_la_baja()
    {
        var sinConsentimiento = await CrearJugador(acepta: false);
        var deBaja = await CrearJugador(acepta: true, baja: true);
        var http = Cliente();
        try
        {
            await http.PutAsJsonAsync($"/api/padel/jugadores/{sinConsentimiento.Id}/preferencias", Franjas((1, "19:00", "21:00")));
            await http.PutAsJsonAsync($"/api/padel/jugadores/{deBaja.Id}/preferencias", Franjas((1, "19:00", "21:00")));

            await using var db = postgres.CrearContexto();
            var a = await db.Contactos.SingleAsync(c => c.Id == sinConsentimiento.Id);
            var b = await db.Contactos.SingleAsync(c => c.Id == deBaja.Id);
            Assert.False(a.AceptaAvisos);
            Assert.Null(a.AceptaAvisosEn);
            Assert.NotNull(b.BajaEn);

            // En la lista se ven como "no recibe avisos", así que nunca serán candidatos.
            var lista = (await Json(await http.GetAsync("/api/padel/jugadores"))).EnumerateArray().ToList();
            Assert.False(lista.Single(j => j.GetProperty("id").GetGuid() == sinConsentimiento.Id).GetProperty("recibeAvisos").GetBoolean());
            Assert.False(lista.Single(j => j.GetProperty("id").GetGuid() == deBaja.Id).GetProperty("recibeAvisos").GetBoolean());
        }
        finally { await Borrar(sinConsentimiento.Id, deBaja.Id); }
    }

    [Fact]
    public async Task Rechaza_datos_invalidos_y_no_cambia_nada()
    {
        var jugador = await CrearJugador(acepta: true);
        var http = Cliente();
        var url = $"/api/padel/jugadores/{jugador.Id}/preferencias";
        try
        {
            await http.PutAsJsonAsync(url, Franjas((1, "19:00", "21:00")));

            Assert.Equal(HttpStatusCode.BadRequest, (await http.PutAsJsonAsync(url, Franjas((7, "19:00", "21:00")))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await http.PutAsJsonAsync(url, Franjas((1, "7pm", "21:00")))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await http.PutAsJsonAsync(url, Franjas((1, "21:00", "19:00")))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await http.PutAsJsonAsync(url, Franjas(Enumerable.Repeat((1, "19:00", "21:00"), 15).ToArray()))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await http.PutAsJsonAsync(url, new { })).StatusCode);

            await using var db = postgres.CrearContexto();
            var prefs = await db.Preferencias.Where(p => p.ContactoId == jugador.Id).ToListAsync();
            Assert.Equal(new TimeOnly(19, 0), Assert.Single(prefs).HoraDesde);
        }
        finally { await Borrar(jugador.Id); }
    }

    [Fact]
    public async Task Editar_un_jugador_de_otro_negocio_o_inexistente_devuelve_404()
    {
        var otro = new Negocio { Id = Guid.NewGuid(), Nombre = "Otro Club", Tipo = "padel", WaPhoneNumberId = "100000000000777", CreadoEn = DateTime.UtcNow };
        var ajeno = new Contacto { Id = Guid.NewGuid(), NegocioId = otro.Id, Telefono = "5491100066666", CreadoEn = DateTime.UtcNow };
        await using (var db = postgres.CrearContexto())
        {
            db.Negocios.Add(otro);
            db.Contactos.Add(ajeno);
            await db.SaveChangesAsync();
        }
        var http = Cliente();

        var deOtro = await http.PutAsJsonAsync($"/api/padel/jugadores/{ajeno.Id}/preferencias", Franjas((1, "19:00", "21:00")));
        var inexistente = await http.PutAsJsonAsync($"/api/padel/jugadores/{Guid.NewGuid()}/preferencias", Franjas((1, "19:00", "21:00")));

        Assert.Equal(HttpStatusCode.NotFound, deOtro.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        await using var db2 = postgres.CrearContexto();
        Assert.Equal(0, await db2.Preferencias.CountAsync(p => p.ContactoId == ajeno.Id));
        await db2.Negocios.Where(n => n.Id == otro.Id).ExecuteDeleteAsync();
    }
}
