using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Asistente.Tests;

/// <summary>
/// A-04: conversaciones en el panel (A4). WhatsApp en modo simulado: las respuestas quedan en la tabla mensajes.
/// Los tokens se firman con una clave de prueba inventada (como en PanelAutenticacionTests).
/// </summary>
[Collection("postgres")]
public class PanelConversacionesTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string UrlSupabase = "https://proyecto-de-prueba.supabase.test";
    private static readonly Guid UsuarioClub = Guid.NewGuid();
    private static readonly Guid UsuarioClub2 = Guid.NewGuid();
    private static readonly Guid UsuarioTaller = Guid.NewGuid();
    private static readonly Guid StaffClub = Guid.Parse("11111111-1111-1111-1111-aaaaaaaaaaaa");
    private static readonly Guid StaffTaller = Guid.Parse("22222222-2222-2222-2222-aaaaaaaaaaaa");
    private readonly Guid _staffClub2 = Guid.NewGuid();

    private readonly ECDsa _clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly List<WebApplicationFactory<Program>> _fabricas = [];
    private readonly List<Guid> _contactos = [];
    private readonly List<string> _telefonos = [];

    public async Task InitializeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Staff.Where(s => s.Id == StaffClub).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, UsuarioClub));
        await db.Staff.Where(s => s.Id == StaffTaller).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, UsuarioTaller));
        db.Staff.Add(new Staff { Id = _staffClub2, NegocioId = AppDbContext.ClubId, Nombre = "Segunda Persona", Rol = "staff", UsuarioId = UsuarioClub2, RecibeAlertas = false });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Contactos.Where(c => _contactos.Contains(c.Id)).ExecuteDeleteAsync();
        await db.Mensajes.Where(m => _telefonos.Contains(m.Telefono)).ExecuteDeleteAsync();
        await db.Staff.Where(s => s.Id == _staffClub2).ExecuteDeleteAsync();
        await db.Staff.Where(s => s.Id == StaffClub || s.Id == StaffTaller).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, (Guid?)null));
        foreach (var f in _fabricas) f.Dispose();
        _clave.Dispose();
    }

    private HttpClient Cliente()
    {
        using var publica = ECDsa.Create(_clave.ExportParameters(false));
        var jwk = JsonWebKeyConverter.ConvertFromECDsaSecurityKey(new ECDsaSecurityKey(publica) { KeyId = "clave-de-prueba" });
        var jwks = JsonSerializer.Serialize(new { keys = new[] { new { kty = jwk.Kty, crv = jwk.Crv, x = jwk.X, y = jwk.Y, kid = jwk.Kid, use = "sig", alg = "ES256" } } });

        var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Db", postgres.ConnectionString);
            b.UseSetting("WhatsApp:Modo", "simulado");
            b.UseSetting("Auth:SupabaseUrl", UrlSupabase);
            b.UseSetting("Auth:Jwks", jwks);
            b.ConfigureServices(s => s.Remove(s.Single(d => d.ImplementationType == typeof(ProcesadorMensajes))));
        });
        _fabricas.Add(f);
        return f.CreateClient();
    }

    private string Token(Guid usuario)
    {
        var credenciales = new SigningCredentials(new ECDsaSecurityKey(_clave) { KeyId = "clave-de-prueba" }, SecurityAlgorithms.EcdsaSha256);
        var ahora = DateTime.UtcNow;
        var token = new JwtSecurityToken(UrlSupabase + "/auth/v1", "authenticated", [new("sub", usuario.ToString())],
            notBefore: ahora.AddMinutes(-30), expires: ahora.AddHours(1), signingCredentials: credenciales);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static HttpRequestMessage Pedido(HttpMethod metodo, string ruta, string? token, object? cuerpo = null)
    {
        var p = new HttpRequestMessage(metodo, ruta);
        if (token is not null) p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (cuerpo is not null) p.Content = JsonContent.Create(cuerpo);
        return p;
    }

    /// <summary>Un contacto con un mensaje del cliente hace <paramref name="horas"/> horas.</summary>
    private async Task<Contacto> Escenario(double horas, DateTime? pausadoHasta = null, Guid? negocioId = null, string texto = "Hola, necesito hablar con alguien")
    {
        var telefono = "5491100088" + Random.Shared.Next(100, 999);
        var contacto = new Contacto
        {
            Id = Guid.NewGuid(), NegocioId = negocioId ?? AppDbContext.ClubId, Telefono = telefono, Nombre = "Cliente Charla",
            PausadoHasta = pausadoHasta, CreadoEn = DateTime.UtcNow
        };
        await using var db = postgres.CrearContexto();
        db.Contactos.Add(contacto);
        db.Mensajes.Add(Msg(contacto, "cliente", texto, DateTime.UtcNow.AddHours(-horas)));
        await db.SaveChangesAsync();
        _contactos.Add(contacto.Id);
        _telefonos.Add(telefono);
        return contacto;
    }

    private static Mensaje Msg(Contacto c, string rol, string texto, DateTime cuando) => new()
    {
        NegocioId = c.NegocioId, Telefono = c.Telefono, Rol = rol, Tipo = "texto",
        Contenido = JsonSerializer.Serialize(new { texto }), CreadoEn = cuando
    };

    private async Task<Contacto> Leer(Guid id)
    {
        await using var db = postgres.CrearContexto();
        return await db.Contactos.AsNoTracking().SingleAsync(c => c.Id == id);
    }

    private async Task<List<Mensaje>> Mensajes(string telefono, string rol)
    {
        await using var db = postgres.CrearContexto();
        return await db.Mensajes.AsNoTracking().Where(m => m.Telefono == telefono && m.Rol == rol).ToListAsync();
    }

    [Fact]
    public async Task Sin_token_responde_401()
    {
        var http = Cliente();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/conversaciones", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Post, $"/api/conversaciones/{Guid.NewGuid()}/responder", null, new { texto = "x" }))).StatusCode);
    }

    [Fact]
    public async Task La_lista_trae_primero_las_derivadas_sin_responder_y_solo_las_de_mi_negocio()
    {
        var reciente = await Escenario(horas: 1);
        var derivada = await Escenario(horas: 5, pausadoHasta: DateTime.UtcNow.AddHours(6));
        var respondida = await Escenario(horas: 6, pausadoHasta: DateTime.UtcNow.AddHours(6));
        var ajena = await Escenario(horas: 1, negocioId: AppDbContext.TallerId);
        await using (var db = postgres.CrearContexto())
        {
            db.Mensajes.Add(Msg(respondida, "persona", "Ya te ayudo", DateTime.UtcNow.AddHours(-5)));
            await db.SaveChangesAsync();
        }

        var lista = await (await Cliente().SendAsync(Pedido(HttpMethod.Get, "/api/conversaciones", Token(UsuarioClub))))
            .Content.ReadFromJsonAsync<JsonElement>();

        var filas = lista.EnumerateArray().ToList();
        var ids = filas.Select(x => x.GetProperty("id").GetGuid()).ToList();
        Assert.DoesNotContain(ajena.Id, ids);
        Assert.True(ids.IndexOf(derivada.Id) < ids.IndexOf(reciente.Id));
        Assert.True(ids.IndexOf(reciente.Id) < ids.IndexOf(respondida.Id));

        var d = filas.Single(x => x.GetProperty("id").GetGuid() == derivada.Id);
        Assert.True(d.GetProperty("derivada").GetBoolean());
        Assert.True(d.GetProperty("sinResponder").GetBoolean());
        Assert.True(d.GetProperty("dentroDeVentana24h").GetBoolean());
        Assert.Equal("Hola, necesito hablar con alguien", d.GetProperty("ultimoMensaje").GetProperty("texto").GetString());
        var r = filas.Single(x => x.GetProperty("id").GetGuid() == respondida.Id);
        Assert.True(r.GetProperty("derivada").GetBoolean());
        Assert.False(r.GetProperty("sinResponder").GetBoolean());
        Assert.False(filas.Single(x => x.GetProperty("id").GetGuid() == reciente.Id).GetProperty("derivada").GetBoolean());
    }

    [Fact]
    public async Task El_detalle_trae_los_mensajes_en_orden_con_el_rol()
    {
        var contacto = await Escenario(horas: 3);
        await using (var db = postgres.CrearContexto())
        {
            db.Mensajes.Add(Msg(contacto, "bot", "Un momento", DateTime.UtcNow.AddHours(-2)));
            db.Mensajes.Add(Msg(contacto, "persona", "Hola, soy Ana", DateTime.UtcNow.AddHours(-1)));
            await db.SaveChangesAsync();
        }

        var r = await Cliente().SendAsync(Pedido(HttpMethod.Get, $"/api/conversaciones/{contacto.Id}", Token(UsuarioClub)));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("dentroDeVentana24h").GetBoolean());
        var mensajes = json.GetProperty("mensajes").EnumerateArray().ToList();
        Assert.Equal(["cliente", "bot", "persona"], mensajes.Select(m => m.GetProperty("rol").GetString()));
        Assert.Equal("Hola, soy Ana", mensajes[2].GetProperty("texto").GetString());
    }

    [Fact]
    public async Task Responder_dentro_de_las_24h_envia_el_texto_y_lo_guarda_como_persona()
    {
        var contacto = await Escenario(horas: 2, pausadoHasta: DateTime.UtcNow.AddHours(6));

        var r = await Cliente().SendAsync(Pedido(HttpMethod.Post, $"/api/conversaciones/{contacto.Id}/responder", Token(UsuarioClub), new { texto = "  Hola, te escribo desde el club.  " }));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var enviado = Assert.Single(await Mensajes(contacto.Telefono, "persona"));
        Assert.Equal("texto", enviado.Tipo);
        Assert.Contains("Hola, te escribo desde el club.", enviado.Contenido);
        Assert.StartsWith("sim.", enviado.WaMessageId);
        Assert.Empty(await Mensajes(contacto.Telefono, "bot"));
        // Responder no devuelve el control al asistente.
        Assert.NotNull((await Leer(contacto.Id)).PausadoHasta);
    }

    [Fact]
    public async Task Responder_fuera_de_las_24h_responde_422_y_no_envia_nada()
    {
        var contacto = await Escenario(horas: 30, pausadoHasta: DateTime.UtcNow.AddHours(6));

        var r = await Cliente().SendAsync(Pedido(HttpMethod.Post, $"/api/conversaciones/{contacto.Id}/responder", Token(UsuarioClub), new { texto = "Hola" }));

        Assert.Equal(422, (int)r.StatusCode);
        Assert.Contains("24 horas", (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        Assert.Empty(await Mensajes(contacto.Telefono, "persona"));
        Assert.Empty(await Mensajes(contacto.Telefono, "bot"));

        var detalle = await (await Cliente().SendAsync(Pedido(HttpMethod.Get, $"/api/conversaciones/{contacto.Id}", Token(UsuarioClub))))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(detalle.GetProperty("dentroDeVentana24h").GetBoolean());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Responder_con_texto_vacio_responde_400(string? texto)
    {
        var contacto = await Escenario(horas: 1);
        var r = await Cliente().SendAsync(Pedido(HttpMethod.Post, $"/api/conversaciones/{contacto.Id}/responder", Token(UsuarioClub), new { texto }));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Empty(await Mensajes(contacto.Telefono, "persona"));
    }

    [Fact]
    public async Task Devolver_al_asistente_limpia_la_pausa()
    {
        var contacto = await Escenario(horas: 1, pausadoHasta: DateTime.UtcNow.AddHours(8));

        var r = await Cliente().SendAsync(Pedido(HttpMethod.Post, $"/api/conversaciones/{contacto.Id}/devolver-al-asistente", Token(UsuarioClub)));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Null((await Leer(contacto.Id)).PausadoHasta);
    }

    [Fact]
    public async Task Un_contacto_de_otro_negocio_responde_404_en_todo_y_no_se_modifica()
    {
        var ajeno = await Escenario(horas: 1, pausadoHasta: DateTime.UtcNow.AddHours(8), negocioId: AppDbContext.TallerId);
        var http = Cliente();
        var token = Token(UsuarioClub);

        Assert.Equal(HttpStatusCode.NotFound, (await http.SendAsync(Pedido(HttpMethod.Get, $"/api/conversaciones/{ajeno.Id}", token))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.SendAsync(Pedido(HttpMethod.Post, $"/api/conversaciones/{ajeno.Id}/responder", token, new { texto = "Hola" }))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.SendAsync(Pedido(HttpMethod.Post, $"/api/conversaciones/{ajeno.Id}/devolver-al-asistente", token))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.SendAsync(Pedido(HttpMethod.Get, $"/api/conversaciones/{Guid.NewGuid()}", token))).StatusCode);

        Assert.NotNull((await Leer(ajeno.Id)).PausadoHasta);
        Assert.Empty(await Mensajes(ajeno.Telefono, "persona"));
        // El dueño del taller sí puede devolverla.
        Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(Pedido(HttpMethod.Post, $"/api/conversaciones/{ajeno.Id}/devolver-al-asistente", Token(UsuarioTaller)))).StatusCode);
    }
}
