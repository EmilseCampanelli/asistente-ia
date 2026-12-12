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

/// <summary>Casos 6 y 7 de la spec 002 por API, más los topes por turno y por día. WhatsApp en modo simulado.</summary>
[Collection("postgres")]
public class PadelTurnosLiberadosTests(PostgresFixture postgres) : IDisposable
{
    private class NegocioFijo : INegocioActual
    {
        public Guid? Id { get; set; } = AppDbContext.ClubId;
        public Task<Guid?> ObtenerNegocioId(HttpContext http, CancellationToken ct) => Task.FromResult(Id);
    }

    private readonly NegocioFijo _actual = new();

    private WebApplicationFactory<Program> Fabrica(bool conLogin) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("ConnectionStrings:Db", postgres.ConnectionString);
        b.UseSetting("WhatsApp:Modo", "simulado");
        b.ConfigureServices(s =>
        {
            s.Remove(s.Single(d => d.ImplementationType == typeof(ProcesadorMensajes)));
            if (conLogin) s.AddSingleton<INegocioActual>(_actual);
        });
    });

    private readonly List<WebApplicationFactory<Program>> _fabricas = [];

    public void Dispose() { foreach (var f in _fabricas) f.Dispose(); }

    private HttpClient Cliente(bool conLogin = true)
    {
        var f = Fabrica(conLogin);
        _fabricas.Add(f);
        return f.CreateClient();
    }

    // Un lunes futuro: los jugadores 1 (19-22), 2 (18-21) y 5 (19-21) suelen jugar a las 19:30; el 10 (20-23) no.
    private static string Lunes()
    {
        var d = DateTime.Today.AddDays(14);
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return d.ToString("yyyy-MM-dd");
    }

    private static object Pedido(string hora = "19:30", string? fecha = null, string cancha = "Cancha 1") =>
        new { cancha, fecha = fecha ?? Lunes(), hora };

    private async Task Limpiar()
    {
        await using var db = postgres.CrearContexto();
        await db.TurnosLiberados.Where(t => t.NegocioId == AppDbContext.ClubId).ExecuteDeleteAsync();
        await db.Contactos.Where(c => c.NegocioId == AppDbContext.ClubId && c.BajaEn != null).ExecuteUpdateAsync(s => s.SetProperty(c => c.BajaEn, (DateTime?)null));
        await db.Negocios.Where(n => n.Id == AppDbContext.ClubId).ExecuteUpdateAsync(s => s.SetProperty(n => n.Config, DatosPruebaPadel.ConfigClub));
    }

    private async Task<int> Plantillas()
    {
        await using var db = postgres.CrearContexto();
        return await db.Mensajes.CountAsync(m => m.NegocioId == AppDbContext.ClubId && m.Tipo == "plantilla");
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Sin_login_los_endpoints_responden_401()
    {
        var r = await Cliente(conLogin: false).PostAsJsonAsync("/api/padel/turnos-liberados/candidatos", Pedido());

        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Caso6_candidatos_muestra_la_cantidad_y_no_crea_ni_envia_nada()
    {
        await Limpiar();
        var antes = await Plantillas();

        var r = await Cliente().PostAsJsonAsync("/api/padel/turnos-liberados/candidatos", Pedido());

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var json = await Json(r);
        Assert.Equal(3, json.GetProperty("candidatos").GetInt32());
        await using var db = postgres.CrearContexto();
        Assert.Equal(0, await db.TurnosLiberados.CountAsync(t => t.NegocioId == AppDbContext.ClubId));
        Assert.Equal(antes, await Plantillas());
    }

    [Fact]
    public async Task Candidatos_excluye_a_quien_se_dio_de_baja()
    {
        await Limpiar();
        await using (var db = postgres.CrearContexto())
            await db.Contactos.Where(c => c.Id == DatosPruebaPadel.IdJugador(1)).ExecuteUpdateAsync(s => s.SetProperty(c => c.BajaEn, DateTime.UtcNow));

        var json = await Json(await Cliente().PostAsJsonAsync("/api/padel/turnos-liberados/candidatos", Pedido()));

        Assert.Equal(2, json.GetProperty("candidatos").GetInt32());
        await Limpiar();
    }

    [Fact]
    public async Task Crear_y_avisar_crea_ofertas_para_los_candidatos_y_envia_la_plantilla()
    {
        await Limpiar();
        var antes = await Plantillas();

        var r = await Cliente().PostAsJsonAsync("/api/padel/turnos-liberados", Pedido());

        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var id = (await Json(r)).GetProperty("id").GetGuid();
        await using var db = postgres.CrearContexto();
        var turno = await db.TurnosLiberados.SingleAsync(t => t.Id == id);
        Assert.Equal("ofrecido", turno.Estado);
        // 19:30 hora de Buenos Aires (UTC-3) = 22:30 UTC; vence 60 minutos antes.
        Assert.Equal(DateTime.Parse($"{Lunes()}T21:30:00"), turno.VenceEn);
        var ofertas = await db.Ofertas.Where(o => o.TurnoLiberadoId == id).Select(o => o.ContactoId).ToListAsync();
        Assert.Equivalent(new[] { 1, 2, 5 }.Select(DatosPruebaPadel.IdJugador), ofertas);
        Assert.Equal(antes + 3, await Plantillas());
        Assert.Equal(3, (await Json(await Cliente().GetAsync("/api/padel/turnos-liberados?desde=" + Lunes())))[0].GetProperty("ofertas").GetInt32());
    }

    [Fact]
    public async Task Respeta_el_tope_de_avisos_por_turno()
    {
        await Limpiar();
        await using (var db = postgres.CrearContexto())
            await db.Negocios.Where(n => n.Id == AppDbContext.ClubId).ExecuteUpdateAsync(s =>
                s.SetProperty(n => n.Config, """{"max_avisos_por_turno":2,"max_avisos_por_dia_por_jugador":1,"vence_min_antes":60}"""));

        var r = await Cliente().PostAsJsonAsync("/api/padel/turnos-liberados", Pedido());

        Assert.Equal(2, (await Json(r)).GetProperty("enviados").GetInt32());
        await using var db2 = postgres.CrearContexto();
        Assert.Equal(2, await db2.Ofertas.CountAsync(o => o.TurnoLiberado!.NegocioId == AppDbContext.ClubId));
        await Limpiar();
    }

    [Fact]
    public async Task Respeta_el_tope_de_un_aviso_por_dia_por_jugador()
    {
        await Limpiar();
        var http = Cliente();
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync("/api/padel/turnos-liberados", Pedido("19:30"))).StatusCode);

        // A las 18:30 solo suele jugar el jugador 2, que ya recibió su aviso de hoy: no hay a quién avisar.
        var segundo = await http.PostAsJsonAsync("/api/padel/turnos-liberados", Pedido("18:30", cancha: "Cancha 2"));

        Assert.Equal(HttpStatusCode.Conflict, segundo.StatusCode);
        await using var db = postgres.CrearContexto();
        Assert.Equal(1, await db.TurnosLiberados.CountAsync(t => t.NegocioId == AppDbContext.ClubId));
        await Limpiar();
    }

    [Fact]
    public async Task Caso7_cancelar_antes_de_avisar_no_envia_nada()
    {
        await Limpiar();
        Guid id;
        await using (var db = postgres.CrearContexto())
        {
            var t = new TurnoLiberado
            {
                Id = Guid.NewGuid(), NegocioId = AppDbContext.ClubId, Cancha = "Cancha 1", Fecha = DateOnly.Parse(Lunes()),
                Hora = new TimeOnly(19, 30), Estado = "borrador", VenceEn = DateTime.UtcNow.AddDays(14), CreadoEn = DateTime.UtcNow
            };
            db.TurnosLiberados.Add(t);
            await db.SaveChangesAsync();
            id = t.Id;
        }
        var antes = await Plantillas();

        var r = await Cliente().PostAsync($"/api/padel/turnos-liberados/{id}/cancelar", null);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        await using var db2 = postgres.CrearContexto();
        Assert.Equal("cancelado", (await db2.TurnosLiberados.SingleAsync(t => t.Id == id)).Estado);
        Assert.Equal(0, await db2.Ofertas.CountAsync(o => o.TurnoLiberadoId == id));
        Assert.Equal(antes, await Plantillas());

        // Ya cancelado: no se puede cancelar de nuevo.
        Assert.Equal(HttpStatusCode.Conflict, (await Cliente().PostAsync($"/api/padel/turnos-liberados/{id}/cancelar", null)).StatusCode);
    }

    [Fact]
    public async Task Cancelar_un_turno_de_otro_negocio_devuelve_404()
    {
        await Limpiar();
        var otro = new Negocio { Id = Guid.NewGuid(), Nombre = "Otro Club", Tipo = "padel", WaPhoneNumberId = "100000000000999", CreadoEn = DateTime.UtcNow };
        var turno = new TurnoLiberado
        {
            Id = Guid.NewGuid(), NegocioId = otro.Id, Cancha = "Cancha 1", Fecha = DateOnly.Parse(Lunes()), Hora = new TimeOnly(19, 30),
            Estado = "ofrecido", VenceEn = DateTime.UtcNow.AddDays(14), CreadoEn = DateTime.UtcNow
        };
        await using (var db = postgres.CrearContexto())
        {
            db.Negocios.Add(otro);
            db.TurnosLiberados.Add(turno);
            await db.SaveChangesAsync();
        }

        var r = await Cliente().PostAsync($"/api/padel/turnos-liberados/{turno.Id}/cancelar", null);

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        await using var db2 = postgres.CrearContexto();
        Assert.Equal("ofrecido", (await db2.TurnosLiberados.SingleAsync(t => t.Id == turno.Id)).Estado);
        await db2.Negocios.Where(n => n.Id == otro.Id).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task Rechaza_fecha_pasada_cancha_inexistente_y_turno_sin_tiempo_para_vencer()
    {
        var http = Cliente();
        var ayer = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd");

        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/padel/turnos-liberados", Pedido(fecha: ayer))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/padel/turnos-liberados", Pedido(cancha: "Cancha 9"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/padel/turnos-liberados/candidatos", Pedido(hora: "7pm"))).StatusCode);
    }
}
