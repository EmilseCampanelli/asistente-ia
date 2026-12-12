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
/// A-03: pedidos de turno en el panel (A3). WhatsApp en modo simulado: el aviso al cliente queda en la tabla mensajes.
/// Los tokens se firman con una clave de prueba inventada (como en PanelAutenticacionTests).
/// </summary>
[Collection("postgres")]
public class PanelPedidosTests(PostgresFixture postgres) : IAsyncLifetime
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

    /// <summary>Un cliente del club con un pedido pendiente. <paramref name="ventana"/>: escribió hace menos de 24 h.</summary>
    private async Task<(Contacto Contacto, Solicitud Solicitud)> Escenario(bool ventana, bool aceptaAvisos = true, Guid? negocioId = null)
    {
        var telefono = "5491100077" + Random.Shared.Next(100, 999);
        var contacto = new Contacto
        {
            Id = Guid.NewGuid(), NegocioId = negocioId ?? AppDbContext.ClubId, Telefono = telefono, Nombre = "Cliente Pedido",
            AceptaAvisos = aceptaAvisos, AceptaAvisosEn = aceptaAvisos ? DateTime.UtcNow : null, CreadoEn = DateTime.UtcNow
        };
        var solicitud = new Solicitud
        {
            Id = Guid.NewGuid(), NegocioId = contacto.NegocioId, ContactoId = contacto.Id,
            Fecha = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3)), Hora = new TimeOnly(21, 0),
            Detalle = JsonSerializer.Serialize(new { jugadores = 4, cancha = "Cancha 1" }), CreadoEn = DateTime.UtcNow
        };
        await using var db = postgres.CrearContexto();
        db.Contactos.Add(contacto);
        db.Solicitudes.Add(solicitud);
        if (ventana)
            db.Mensajes.Add(new Mensaje { NegocioId = contacto.NegocioId, Telefono = telefono, Rol = "cliente", Tipo = "texto", Contenido = "{}", CreadoEn = DateTime.UtcNow.AddHours(-2) });
        await db.SaveChangesAsync();
        _contactos.Add(contacto.Id);
        _telefonos.Add(telefono);
        return (contacto, solicitud);
    }

    private async Task<Solicitud> Leer(Guid id)
    {
        await using var db = postgres.CrearContexto();
        return await db.Solicitudes.AsNoTracking().SingleAsync(s => s.Id == id);
    }

    private async Task<List<Mensaje>> Avisos(string telefono)
    {
        await using var db = postgres.CrearContexto();
        return await db.Mensajes.AsNoTracking().Where(m => m.Telefono == telefono && m.Rol == "bot").ToListAsync();
    }

    [Fact]
    public async Task Sin_token_responde_401()
    {
        var http = Cliente();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/solicitudes", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{Guid.NewGuid()}/confirmar", null))).StatusCode);
    }

    [Fact]
    public async Task Lista_solo_los_pedidos_de_mi_negocio_y_filtra_por_estado()
    {
        var (_, propio) = await Escenario(ventana: true);
        var (_, resuelto) = await Escenario(ventana: true);
        var (_, ajeno) = await Escenario(ventana: true, negocioId: AppDbContext.TallerId);
        await using (var db = postgres.CrearContexto())
            await db.Solicitudes.Where(s => s.Id == resuelto.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Estado, "confirmada"));
        var http = Cliente();

        var pendientes = await (await http.SendAsync(Pedido(HttpMethod.Get, "/api/solicitudes?estado=pendiente", Token(UsuarioClub))))
            .Content.ReadFromJsonAsync<JsonElement>();
        var todas = await (await http.SendAsync(Pedido(HttpMethod.Get, "/api/solicitudes", Token(UsuarioClub))))
            .Content.ReadFromJsonAsync<JsonElement>();

        var idsPendientes = pendientes.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(propio.Id, idsPendientes);
        Assert.DoesNotContain(resuelto.Id, idsPendientes);
        Assert.DoesNotContain(ajeno.Id, idsPendientes);
        var idsTodas = todas.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(resuelto.Id, idsTodas);
        Assert.DoesNotContain(ajeno.Id, idsTodas);

        var fila = pendientes.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == propio.Id);
        Assert.Equal("Cliente Pedido", fila.GetProperty("contacto").GetProperty("nombre").GetString());
        Assert.Equal(4, fila.GetProperty("detalle").GetProperty("jugadores").GetInt32());
        Assert.Equal("21:00:00", fila.GetProperty("hora").GetString());
    }

    [Fact]
    public async Task Estado_invalido_responde_400()
    {
        var r = await Cliente().SendAsync(Pedido(HttpMethod.Get, "/api/solicitudes?estado=cualquiera", Token(UsuarioClub)));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Confirmar_dentro_de_las_24h_guarda_quien_y_avisa_por_texto_con_el_mensaje()
    {
        var (contacto, solicitud) = await Escenario(ventana: true);

        var r = await Cliente().SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{solicitud.Id}/confirmar", Token(UsuarioClub), new { mensaje = "Te esperamos, cancha 2." }));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("confirmada", json.GetProperty("estado").GetString());
        Assert.True(json.GetProperty("avisado").GetBoolean());

        var guardada = await Leer(solicitud.Id);
        Assert.Equal("confirmada", guardada.Estado);
        Assert.Equal(StaffClub, guardada.ResueltaPor);
        Assert.Equal("Te esperamos, cancha 2.", guardada.RespuestaStaff);
        Assert.NotNull(guardada.ResueltoEn);

        var aviso = Assert.Single(await Avisos(contacto.Telefono));
        Assert.Equal("texto", aviso.Tipo);
        Assert.Contains("confirmado", aviso.Contenido);
        Assert.Contains("Te esperamos, cancha 2.", aviso.Contenido);
    }

    [Fact]
    public async Task Rechazar_sin_mensaje_funciona_sin_cuerpo()
    {
        var (_, solicitud) = await Escenario(ventana: true);

        var r = await Cliente().SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{solicitud.Id}/rechazar", Token(UsuarioClub)));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var guardada = await Leer(solicitud.Id);
        Assert.Equal("rechazada", guardada.Estado);
        Assert.Null(guardada.RespuestaStaff);
    }

    [Fact]
    public async Task Fuera_de_las_24h_avisa_con_la_plantilla_si_acepto_avisos()
    {
        var (contacto, solicitud) = await Escenario(ventana: false);

        var r = await Cliente().SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{solicitud.Id}/rechazar", Token(UsuarioClub), new { mensaje = "No hay lugar." }));

        Assert.True((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avisado").GetBoolean());
        var aviso = Assert.Single(await Avisos(contacto.Telefono));
        Assert.Equal("plantilla", aviso.Tipo);
        Assert.Contains("solicitud_actualizada", aviso.Contenido);
    }

    [Fact]
    public async Task Fuera_de_las_24h_y_sin_consentimiento_resuelve_pero_no_avisa()
    {
        var (contacto, solicitud) = await Escenario(ventana: false, aceptaAvisos: false);

        var r = await Cliente().SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{solicitud.Id}/confirmar", Token(UsuarioClub)));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.False((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avisado").GetBoolean());
        Assert.Equal("confirmada", (await Leer(solicitud.Id)).Estado);
        Assert.Empty(await Avisos(contacto.Telefono));
    }

    [Fact]
    public async Task Mensaje_demasiado_largo_responde_400_y_no_resuelve()
    {
        var (_, solicitud) = await Escenario(ventana: true);

        var r = await Cliente().SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{solicitud.Id}/confirmar", Token(UsuarioClub), new { mensaje = new string('a', 501) }));

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("pendiente", (await Leer(solicitud.Id)).Estado);
    }

    [Fact]
    public async Task Resolver_un_pedido_ya_resuelto_responde_409_con_quien_lo_resolvio()
    {
        var (contacto, solicitud) = await Escenario(ventana: true);
        var http = Cliente();
        await http.SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{solicitud.Id}/confirmar", Token(UsuarioClub)));

        var r = await http.SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{solicitud.Id}/rechazar", Token(UsuarioClub2)));

        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Staff Club Prueba", json.GetProperty("resueltaPor").GetString());
        Assert.Contains("Ya lo resolvió Staff Club Prueba", json.GetProperty("error").GetString());
        var guardada = await Leer(solicitud.Id);
        Assert.Equal("confirmada", guardada.Estado);
        Assert.Equal(StaffClub, guardada.ResueltaPor);
        Assert.Single(await Avisos(contacto.Telefono));
    }

    [Fact]
    public async Task Dos_personas_a_la_vez_gana_una_sola_y_el_cliente_recibe_un_solo_aviso()
    {
        var (contacto, solicitud) = await Escenario(ventana: true);
        var http = Cliente();

        var rs = await Task.WhenAll(
            http.SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{solicitud.Id}/confirmar", Token(UsuarioClub))),
            http.SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{solicitud.Id}/rechazar", Token(UsuarioClub2))));

        Assert.Equal(1, rs.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, rs.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var guardada = await Leer(solicitud.Id);
        Assert.NotEqual("pendiente", guardada.Estado);
        Assert.Single(await Avisos(contacto.Telefono));
    }

    [Fact]
    public async Task Un_pedido_de_otro_negocio_responde_404_y_no_se_modifica()
    {
        var (_, ajeno) = await Escenario(ventana: true, negocioId: AppDbContext.TallerId);
        var http = Cliente();

        var confirmar = await http.SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{ajeno.Id}/confirmar", Token(UsuarioClub)));
        var rechazar = await http.SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{ajeno.Id}/rechazar", Token(UsuarioClub)));
        var inexistente = await http.SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{Guid.NewGuid()}/confirmar", Token(UsuarioClub)));

        Assert.Equal(HttpStatusCode.NotFound, confirmar.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, rechazar.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Equal("pendiente", (await Leer(ajeno.Id)).Estado);

        // El dueño del taller sí puede resolverlo.
        var propio = await http.SendAsync(Pedido(HttpMethod.Post, $"/api/solicitudes/{ajeno.Id}/confirmar", Token(UsuarioTaller)));
        Assert.Equal(HttpStatusCode.OK, propio.StatusCode);
    }
}
