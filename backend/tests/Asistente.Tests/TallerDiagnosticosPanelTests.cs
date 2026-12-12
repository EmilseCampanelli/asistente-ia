using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Taller;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Asistente.Tests;

/// <summary>
/// T-09: endpoints de diagnósticos y corrección del mecánico (spec 003 T3, spec 004 A8). Tokens firmados con una clave de
/// prueba inventada; datos inventados.
/// </summary>
[Collection("postgres")]
public class TallerDiagnosticosPanelTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string UrlSupabase = "https://proyecto-de-prueba.supabase.test";
    private static readonly Guid UsuarioClub = Guid.NewGuid();
    private static readonly Guid UsuarioTaller = Guid.NewGuid();
    private static readonly Guid StaffClub = Guid.Parse("11111111-1111-1111-1111-aaaaaaaaaaaa");
    private static readonly Guid StaffTaller = Guid.Parse("22222222-2222-2222-2222-aaaaaaaaaaaa");

    private readonly ECDsa _clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly List<WebApplicationFactory<Program>> _fabricas = [];
    private readonly List<Guid> _contactos = [];

    public async Task InitializeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Staff.Where(s => s.Id == StaffClub).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, UsuarioClub));
        await db.Staff.Where(s => s.Id == StaffTaller).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, UsuarioTaller));
    }

    public async Task DisposeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Contactos.Where(c => _contactos.Contains(c.Id)).ExecuteDeleteAsync();   // borra en cascada diagnósticos y vehículos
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
            b.UseSetting("WhatsApp:Token", "token-de-prueba");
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

    private static int _secuencia;

    /// <summary>Un cliente con vehículo y un diagnóstico propios de la prueba, en el negocio indicado.</summary>
    private async Task<Diagnostico> Escenario(string urgencia, DateTime creadoEn, Guid? negocioId = null, bool conVehiculo = true)
    {
        var n = Interlocked.Increment(ref _secuencia);
        var negocio = negocioId ?? AppDbContext.TallerId;
        var contacto = new Contacto
        {
            Id = Guid.NewGuid(), NegocioId = negocio, Telefono = "54911000400" + (100 + n), Nombre = $"Cliente Diag {n}", CreadoEn = DateTime.UtcNow
        };
        var vehiculo = new Vehiculo { Id = Guid.NewGuid(), NegocioId = negocio, ContactoId = contacto.Id, Patente = $"DG{n:D3}ZZ", Marca = "Fiat", Modelo = "Cronos" };
        var diagnostico = new Diagnostico
        {
            Id = Guid.NewGuid(), NegocioId = negocio, ContactoId = contacto.Id, VehiculoId = conVehiculo ? vehiculo.Id : null,
            Sintomas = $"Ruido al frenar {n}", CausasPosibles = JsonSerializer.Serialize(new[] { "Pastillas gastadas", "Disco alabeado" }),
            Urgencia = urgencia, Resumen = "Ruido metálico desde hace una semana", CreadoEn = creadoEn
        };
        await using var db = postgres.CrearContexto();
        db.Contactos.Add(contacto);
        db.Vehiculos.Add(vehiculo);
        db.Diagnosticos.Add(diagnostico);
        await db.SaveChangesAsync();
        _contactos.Add(contacto.Id);
        return diagnostico;
    }

    private async Task<string?> CorreccionGuardada(Guid id)
    {
        await using var db = postgres.CrearContexto();
        return await db.Diagnosticos.AsNoTracking().Where(d => d.Id == id).Select(d => d.CorreccionMecanico).SingleAsync();
    }

    private HttpRequestMessage Corregir(Guid id, object? cuerpo, Guid? usuario = null) =>
        Pedido(HttpMethod.Put, $"/api/taller/diagnosticos/{id}/correccion", Token(usuario ?? UsuarioTaller), cuerpo);

    [Fact]
    public async Task Sin_token_responde_401_y_un_usuario_de_club_403()
    {
        var http = Cliente();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/taller/diagnosticos", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/taller/diagnosticos", Token(UsuarioClub)))).StatusCode);
        var d = await Escenario("alta", DateTime.UtcNow);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(Corregir(d.Id, new { correccion = "x" }, UsuarioClub))).StatusCode);
        Assert.Null(await CorreccionGuardada(d.Id));
    }

    [Fact]
    public async Task Lista_los_del_negocio_mas_recientes_primero_con_causas_como_lista_y_sin_los_de_otro_negocio()
    {
        var ahora = DateTime.UtcNow.AddMinutes(5);
        var viejo = await Escenario("baja", ahora.AddMinutes(-10));
        var nuevo = await Escenario("alta", ahora);
        var sinVehiculo = await Escenario("media", ahora.AddMinutes(-5), conVehiculo: false);
        var ajeno = await Escenario("alta", ahora.AddMinutes(1), negocioId: AppDbContext.ClubId);

        var r = await Cliente().SendAsync(Pedido(HttpMethod.Get, "/api/taller/diagnosticos", Token(UsuarioTaller)));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var filas = (await r.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
        var ids = filas.Select(f => f.GetProperty("id").GetGuid()).ToList();
        Assert.DoesNotContain(ajeno.Id, ids);
        Assert.Equal([nuevo.Id, sinVehiculo.Id, viejo.Id], ids.Where(i => i == nuevo.Id || i == sinVehiculo.Id || i == viejo.Id).ToList());
        Assert.Equal(nuevo.Id, ids[0]);

        var fila = filas[0];
        Assert.Equal("alta", fila.GetProperty("urgencia").GetString());
        Assert.Equal(["Pastillas gastadas", "Disco alabeado"], fila.GetProperty("causasPosibles").EnumerateArray().Select(c => c.GetString()!).ToArray());
        Assert.Equal(JsonValueKind.Null, fila.GetProperty("correccionMecanico").ValueKind);
        Assert.StartsWith("DG", fila.GetProperty("vehiculo").GetProperty("patente").GetString());
        Assert.StartsWith("Cliente Diag", fila.GetProperty("cliente").GetProperty("nombre").GetString());
        Assert.Equal(JsonValueKind.Null, filas.Single(f => f.GetProperty("id").GetGuid() == sinVehiculo.Id).GetProperty("vehiculo").ValueKind);
    }

    [Fact]
    public async Task Guarda_la_correccion_la_muestra_en_la_lista_y_se_puede_reemplazar()
    {
        var d = await Escenario("alta", DateTime.UtcNow.AddMinutes(5));
        var http = Cliente();

        var r = await http.SendAsync(Corregir(d.Id, new { correccion = "  Eran las pastillas, cambiadas.  " }));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("Eran las pastillas, cambiadas.", await CorreccionGuardada(d.Id));
        var lista = await (await http.SendAsync(Pedido(HttpMethod.Get, "/api/taller/diagnosticos", Token(UsuarioTaller)))).Content.ReadFromJsonAsync<JsonElement>();
        var fila = lista.EnumerateArray().Single(f => f.GetProperty("id").GetGuid() == d.Id);
        Assert.Equal("Eran las pastillas, cambiadas.", fila.GetProperty("correccionMecanico").GetString());
        Assert.Equal("Pastillas gastadas", fila.GetProperty("causasPosibles")[0].GetString());   // lo de la IA no cambia

        await http.SendAsync(Corregir(d.Id, new { correccion = "Además, discos rectificados." }));
        Assert.Equal("Además, discos rectificados.", await CorreccionGuardada(d.Id));
    }

    [Fact]
    public async Task Correccion_vacia_o_demasiado_larga_responde_400_y_no_cambia_nada()
    {
        var d = await Escenario("media", DateTime.UtcNow);
        var http = Cliente();
        await http.SendAsync(Corregir(d.Id, new { correccion = "Original" }));

        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Corregir(d.Id, new { correccion = "   " }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Corregir(d.Id, new { }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Corregir(d.Id, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Corregir(d.Id, new { correccion = new string('a', Diagnosticos.MaxLargoCorreccion + 1) }))).StatusCode);
        Assert.Equal("Original", await CorreccionGuardada(d.Id));

        await http.SendAsync(Corregir(d.Id, new { correccion = new string('a', Diagnosticos.MaxLargoCorreccion) }));
        Assert.Equal(Diagnosticos.MaxLargoCorreccion, (await CorreccionGuardada(d.Id))!.Length);
    }

    [Fact]
    public async Task Correccion_de_un_diagnostico_de_otro_negocio_o_inexistente_responde_404_y_no_lo_toca()
    {
        var ajeno = await Escenario("alta", DateTime.UtcNow, negocioId: AppDbContext.ClubId);
        var http = Cliente();

        Assert.Equal(HttpStatusCode.NotFound, (await http.SendAsync(Corregir(ajeno.Id, new { correccion = "Intento" }))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.SendAsync(Corregir(Guid.NewGuid(), new { correccion = "Intento" }))).StatusCode);
        Assert.Null(await CorreccionGuardada(ajeno.Id));
    }
}
