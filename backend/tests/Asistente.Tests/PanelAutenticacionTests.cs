using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Padel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Asistente.Tests;

/// <summary>
/// A-02: login con JWT, usuario actual, CORS y /api/yo. Los tokens se firman con una clave de prueba
/// generada acá (ES256, como Supabase); la API la conoce por Auth:Jwks. No hay llamadas a Supabase.
/// </summary>
[Collection("postgres")]
public class PanelAutenticacionTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string UrlSupabase = "https://proyecto-de-prueba.supabase.test";
    private const string Emisor = UrlSupabase + "/auth/v1";
    private const string OrigenPanel = "https://panel-de-prueba.test";

    private static readonly Guid UsuarioClub = Guid.NewGuid();
    private static readonly Guid UsuarioTaller = Guid.NewGuid();
    private static readonly Guid StaffClub = Guid.Parse("11111111-1111-1111-1111-aaaaaaaaaaaa");
    private static readonly Guid StaffTaller = Guid.Parse("22222222-2222-2222-2222-aaaaaaaaaaaa");

    private readonly ECDsa _clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly List<WebApplicationFactory<Program>> _fabricas = [];

    public async Task InitializeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Staff.Where(s => s.Id == StaffClub).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, UsuarioClub));
        await db.Staff.Where(s => s.Id == StaffTaller).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, UsuarioTaller));
    }

    public async Task DisposeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Staff.Where(s => s.Id == StaffClub || s.Id == StaffTaller)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, (Guid?)null));
        foreach (var f in _fabricas) f.Dispose();
        _clave.Dispose();
    }

    private string JwksPublico()
    {
        using var publica = ECDsa.Create(_clave.ExportParameters(false));
        var jwk = JsonWebKeyConverter.ConvertFromECDsaSecurityKey(new ECDsaSecurityKey(publica) { KeyId = "clave-de-prueba" });
        return JsonSerializer.Serialize(new { keys = new[] { new { kty = jwk.Kty, crv = jwk.Crv, x = jwk.X, y = jwk.Y, kid = jwk.Kid, use = "sig", alg = "ES256" } } });
    }

    private HttpClient Cliente(bool configurado = true)
    {
        var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Db", postgres.ConnectionString);
            b.UseSetting("WhatsApp:Modo", "simulado");
            b.UseSetting("Panel:Url", OrigenPanel + "/");
            if (configurado)
            {
                b.UseSetting("Auth:SupabaseUrl", UrlSupabase);
                b.UseSetting("Auth:Jwks", JwksPublico());
            }
            b.ConfigureServices(s => s.Remove(s.Single(d => d.ImplementationType == typeof(ProcesadorMensajes))));
        });
        _fabricas.Add(f);
        return f.CreateClient();
    }

    private string Token(Guid usuario, string emisor = Emisor, string audiencia = "authenticated", ECDsa? clave = null, TimeSpan? vence = null)
    {
        var credenciales = new SigningCredentials(new ECDsaSecurityKey(clave ?? _clave) { KeyId = "clave-de-prueba" }, SecurityAlgorithms.EcdsaSha256);
        var ahora = DateTime.UtcNow;
        var vencimiento = ahora + (vence ?? TimeSpan.FromHours(1));
        var token = new JwtSecurityToken(emisor, audiencia, [new("sub", usuario.ToString())],
            notBefore: ahora.AddMinutes(-30),
            expires: vencimiento, signingCredentials: credenciales);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static HttpRequestMessage Pedido(HttpMethod metodo, string ruta, string? token, object? cuerpo = null)
    {
        var p = new HttpRequestMessage(metodo, ruta);
        if (token is not null) p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (cuerpo is not null) p.Content = JsonContent.Create(cuerpo);
        return p;
    }

    [Fact]
    public async Task Yo_sin_token_responde_401()
    {
        var r = await Cliente().SendAsync(Pedido(HttpMethod.Get, "/api/yo", null));
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Yo_con_token_valido_devuelve_usuario_rol_y_negocio()
    {
        var r = await Cliente().SendAsync(Pedido(HttpMethod.Get, "/api/yo", Token(UsuarioClub)));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("dueno", json.GetProperty("rol").GetString());
        Assert.Equal(AppDbContext.ClubId, json.GetProperty("negocio").GetProperty("id").GetGuid());
        Assert.Equal("padel", json.GetProperty("negocio").GetProperty("tipo").GetString());
        Assert.Equal(UsuarioClub, json.GetProperty("usuario").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Yo_de_un_usuario_del_taller_devuelve_su_propio_negocio()
    {
        var r = await Cliente().SendAsync(Pedido(HttpMethod.Get, "/api/yo", Token(UsuarioTaller)));

        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("taller", json.GetProperty("negocio").GetProperty("tipo").GetString());
        Assert.Equal(AppDbContext.TallerId, json.GetProperty("negocio").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Usuario_valido_sin_staff_recibe_403()
    {
        var r = await Cliente().SendAsync(Pedido(HttpMethod.Get, "/api/yo", Token(Guid.NewGuid())));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Tokens_invalidos_reciben_401()
    {
        var http = Cliente();
        using var otraClave = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var casos = new Dictionary<string, string>
        {
            ["firmado con otra clave"] = Token(UsuarioClub, clave: otraClave),
            ["vencido"] = Token(UsuarioClub, vence: TimeSpan.FromMinutes(-10)),
            ["otro emisor"] = Token(UsuarioClub, emisor: "https://otro.test/auth/v1"),
            ["otra audiencia"] = Token(UsuarioClub, audiencia: "otra"),
            ["basura"] = "esto.no.es-un-token"
        };
        foreach (var (caso, token) in casos)
            Assert.True(HttpStatusCode.Unauthorized == (await http.SendAsync(Pedido(HttpMethod.Get, "/api/yo", token))).StatusCode, caso);
    }

    [Fact]
    public async Task Sin_configuracion_de_Auth_la_app_arranca_y_rechaza_todo_token()
    {
        var http = Cliente(configurado: false);

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/salud")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/yo", Token(UsuarioClub)))).StatusCode);
    }

    [Fact]
    public async Task Un_usuario_recibe_404_al_pedir_datos_de_otro_negocio_A1()
    {
        var jugador = new Contacto
        {
            Id = Guid.NewGuid(), NegocioId = AppDbContext.ClubId, Telefono = "5491100088" + Random.Shared.Next(100, 999),
            Nombre = "Jugador A1", CreadoEn = DateTime.UtcNow
        };
        await using (var db = postgres.CrearContexto())
        {
            db.Contactos.Add(jugador);
            await db.SaveChangesAsync();
        }
        try
        {
            var http = Cliente();
            var ruta = $"/api/padel/jugadores/{jugador.Id}/preferencias";
            var cuerpo = new { franjas = Array.Empty<object>() };

            var delTaller = await http.SendAsync(Pedido(HttpMethod.Put, ruta, Token(UsuarioTaller), cuerpo));
            var delClub = await http.SendAsync(Pedido(HttpMethod.Put, ruta, Token(UsuarioClub), cuerpo));

            Assert.Equal(HttpStatusCode.NotFound, delTaller.StatusCode);
            Assert.Equal(HttpStatusCode.OK, delClub.StatusCode);

            // Y la lista del taller no incluye al jugador del club.
            var lista = await (await http.SendAsync(Pedido(HttpMethod.Get, "/api/padel/jugadores", Token(UsuarioTaller))))
                .Content.ReadFromJsonAsync<JsonElement>();
            Assert.DoesNotContain(lista.EnumerateArray(), j => j.GetProperty("id").GetGuid() == jugador.Id);
        }
        finally
        {
            await using var db = postgres.CrearContexto();
            await db.Contactos.Where(c => c.Id == jugador.Id).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task Los_endpoints_del_panel_sin_token_siguen_en_401()
    {
        var r = await Cliente().SendAsync(Pedido(HttpMethod.Get, "/api/padel/jugadores", null));
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Cors_permite_solo_el_origen_del_panel()
    {
        var http = Cliente();

        var propio = Pedido(HttpMethod.Get, "/salud", null);
        propio.Headers.Add("Origin", OrigenPanel);
        var ajeno = Pedido(HttpMethod.Get, "/salud", null);
        ajeno.Headers.Add("Origin", "https://otro-sitio.test");

        var rPropio = await http.SendAsync(propio);
        var rAjeno = await http.SendAsync(ajeno);

        Assert.Equal(OrigenPanel, rPropio.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False(rAjeno.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Cors_responde_el_preflight_con_Authorization_del_panel()
    {
        var pre = new HttpRequestMessage(HttpMethod.Options, "/api/yo");
        pre.Headers.Add("Origin", OrigenPanel);
        pre.Headers.Add("Access-Control-Request-Method", "GET");
        pre.Headers.Add("Access-Control-Request-Headers", "authorization");

        var r = await Cliente().SendAsync(pre);

        Assert.True(r.IsSuccessStatusCode);
        Assert.Equal(OrigenPanel, r.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }
}
