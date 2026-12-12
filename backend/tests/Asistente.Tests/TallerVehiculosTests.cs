using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Taller;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Asistente.Tests;

/// <summary>
/// T-03: vehículos y cambio de estado con aviso al cliente (casos 3 y 4 de la spec). WhatsApp en modo simulado:
/// el aviso queda en la tabla mensajes. Los tokens se firman con una clave de prueba inventada.
/// </summary>
[Collection("postgres")]
public class TallerVehiculosTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string UrlSupabase = "https://proyecto-de-prueba.supabase.test";
    private static readonly Guid UsuarioClub = Guid.NewGuid();
    private static readonly Guid UsuarioTaller = Guid.NewGuid();
    private static readonly Guid StaffClub = Guid.Parse("11111111-1111-1111-1111-aaaaaaaaaaaa");
    private static readonly Guid StaffTaller = Guid.Parse("22222222-2222-2222-2222-aaaaaaaaaaaa");

    private readonly ECDsa _clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly List<WebApplicationFactory<Program>> _fabricas = [];
    private readonly List<Guid> _contactos = [];
    private readonly List<string> _telefonos = [];

    public async Task InitializeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Staff.Where(s => s.Id == StaffClub).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, UsuarioClub));
        await db.Staff.Where(s => s.Id == StaffTaller).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, UsuarioTaller));
    }

    public async Task DisposeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Contactos.Where(c => _contactos.Contains(c.Id)).ExecuteDeleteAsync();   // borra en cascada vehículos y órdenes
        await db.Mensajes.Where(m => _telefonos.Contains(m.Telefono)).ExecuteDeleteAsync();
        await db.Staff.Where(s => s.Id == StaffClub || s.Id == StaffTaller).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, (Guid?)null));
        foreach (var f in _fabricas) f.Dispose();
        _clave.Dispose();
    }

    /// <summary>Handler que simula que Meta rechaza todos los envíos (para probar que el estado queda igual).</summary>
    private class MetaRechaza : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
    }

    private HttpClient Cliente(bool metaFalla = false)
    {
        using var publica = ECDsa.Create(_clave.ExportParameters(false));
        var jwk = JsonWebKeyConverter.ConvertFromECDsaSecurityKey(new ECDsaSecurityKey(publica) { KeyId = "clave-de-prueba" });
        var jwks = JsonSerializer.Serialize(new { keys = new[] { new { kty = jwk.Kty, crv = jwk.Crv, x = jwk.X, y = jwk.Y, kid = jwk.Kid, use = "sig", alg = "ES256" } } });

        var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:Db", postgres.ConnectionString);
            b.UseSetting("WhatsApp:Modo", metaFalla ? "real" : "simulado");
            b.UseSetting("WhatsApp:Token", "token-de-prueba");
            b.UseSetting("Auth:SupabaseUrl", UrlSupabase);
            b.UseSetting("Auth:Jwks", jwks);
            b.ConfigureServices(s =>
            {
                s.Remove(s.Single(d => d.ImplementationType == typeof(ProcesadorMensajes)));
                if (metaFalla) s.AddHttpClient<ClienteWhatsApp>().ConfigurePrimaryHttpMessageHandler(() => new MetaRechaza());
            });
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

    /// <summary>Un cliente del taller con un vehículo propio de la prueba. <paramref name="ventana"/>: escribió hace menos de 24 h.</summary>
    private async Task<(Contacto Contacto, Vehiculo Vehiculo)> Escenario(bool ventana, bool aceptaAvisos = true, Guid? negocioId = null)
    {
        var n = Interlocked.Increment(ref _secuencia);
        var telefono = "54911000300" + (100 + n);
        var contacto = new Contacto
        {
            Id = Guid.NewGuid(), NegocioId = negocioId ?? AppDbContext.TallerId, Telefono = telefono, Nombre = $"Cliente Taller {n}",
            AceptaAvisos = aceptaAvisos, AceptaAvisosEn = aceptaAvisos ? DateTime.UtcNow : null, CreadoEn = DateTime.UtcNow
        };
        var vehiculo = new Vehiculo
        {
            Id = Guid.NewGuid(), NegocioId = contacto.NegocioId, ContactoId = contacto.Id, Patente = $"TT{n:D3}ZZ",
            Marca = "Fiat", Modelo = "Cronos", Anio = 2020, Km = 50000, UltimoService = new DateOnly(2026, 1, 10)
        };
        await using var db = postgres.CrearContexto();
        db.Contactos.Add(contacto);
        db.Vehiculos.Add(vehiculo);
        if (ventana)
            db.Mensajes.Add(new Mensaje { NegocioId = contacto.NegocioId, Telefono = telefono, Rol = "cliente", Tipo = "texto", Contenido = "{}", CreadoEn = DateTime.UtcNow.AddHours(-2) });
        await db.SaveChangesAsync();
        _contactos.Add(contacto.Id);
        _telefonos.Add(telefono);
        return (contacto, vehiculo);
    }

    private async Task<List<Mensaje>> Avisos(string telefono)
    {
        await using var db = postgres.CrearContexto();
        return await db.Mensajes.AsNoTracking().Where(m => m.Telefono == telefono && m.Rol == "bot").ToListAsync();
    }

    private async Task<List<Orden>> Ordenes(Guid vehiculoId)
    {
        await using var db = postgres.CrearContexto();
        return await db.Ordenes.AsNoTracking().Where(o => o.VehiculoId == vehiculoId).ToListAsync();
    }

    private static HttpRequestMessage Estado(Guid vehiculo, string estado, Guid usuario, TallerVehiculosTests t) =>
        Pedido(HttpMethod.Put, $"/api/taller/vehiculos/{vehiculo}/estado", t.Token(usuario), new { estado });

    [Fact]
    public async Task Sin_token_responde_401_y_un_usuario_de_club_responde_403()
    {
        var http = Cliente();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/taller/vehiculos", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/taller/vehiculos", Token(UsuarioClub)))).StatusCode);
    }

    [Fact]
    public async Task Caso3_marcar_listo_dentro_de_las_24h_avisa_por_texto_y_el_panel_muestra_avisado()
    {
        var (contacto, vehiculo) = await Escenario(ventana: true);
        var http = Cliente();

        var r = await http.SendAsync(Estado(vehiculo.Id, "listo", UsuarioTaller, this));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(json.GetProperty("avisado").GetBoolean());
        var aviso = Assert.Single(await Avisos(contacto.Telefono));
        Assert.Equal("texto", aviso.Tipo);
        Assert.Contains("listo para retirar", aviso.Contenido);
        Assert.Contains(vehiculo.Patente, aviso.Contenido);

        var orden = Assert.Single(await Ordenes(vehiculo.Id));
        Assert.Equal("listo", orden.Estado);
        Assert.True(orden.Abierta);
        Assert.NotNull(orden.AvisadoEn);

        var lista = await (await http.SendAsync(Pedido(HttpMethod.Get, $"/api/taller/vehiculos?buscar={vehiculo.Patente}", Token(UsuarioTaller))))
            .Content.ReadFromJsonAsync<JsonElement>();
        var fila = Assert.Single(lista.EnumerateArray());
        Assert.Equal("listo", fila.GetProperty("orden").GetProperty("estado").GetString());
        Assert.NotEqual(JsonValueKind.Null, fila.GetProperty("orden").GetProperty("avisadoEn").ValueKind);
    }

    [Fact]
    public async Task Fuera_de_las_24h_avisa_con_la_plantilla_estado_vehiculo_si_acepto_avisos()
    {
        var (contacto, vehiculo) = await Escenario(ventana: false);

        var r = await Cliente().SendAsync(Estado(vehiculo.Id, "en_reparacion", UsuarioTaller, this));

        Assert.True((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avisado").GetBoolean());
        var aviso = Assert.Single(await Avisos(contacto.Telefono));
        Assert.Equal("plantilla", aviso.Tipo);
        Assert.Contains("estado_vehiculo", aviso.Contenido);
        Assert.NotNull(Assert.Single(await Ordenes(vehiculo.Id)).AvisadoEn);
    }

    [Fact]
    public async Task Fuera_de_las_24h_y_sin_consentimiento_cambia_el_estado_pero_no_avisa()
    {
        var (contacto, vehiculo) = await Escenario(ventana: false, aceptaAvisos: false);

        var r = await Cliente().SendAsync(Estado(vehiculo.Id, "recibido", UsuarioTaller, this));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.False((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avisado").GetBoolean());
        Assert.Empty(await Avisos(contacto.Telefono));
        var orden = Assert.Single(await Ordenes(vehiculo.Id));
        Assert.Equal("recibido", orden.Estado);
        Assert.Null(orden.AvisadoEn);
    }

    [Fact]
    public async Task Si_el_aviso_falla_el_cambio_de_estado_queda()
    {
        var (contacto, vehiculo) = await Escenario(ventana: true);

        var r = await Cliente(metaFalla: true).SendAsync(Estado(vehiculo.Id, "listo", UsuarioTaller, this));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.False((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avisado").GetBoolean());
        Assert.Empty(await Avisos(contacto.Telefono));
        var orden = Assert.Single(await Ordenes(vehiculo.Id));
        Assert.Equal("listo", orden.Estado);
        Assert.Null(orden.AvisadoEn);
    }

    [Fact]
    public async Task Entregado_cierra_la_orden_sin_avisar_y_un_estado_nuevo_abre_otra()
    {
        var (contacto, vehiculo) = await Escenario(ventana: true);
        var http = Cliente();
        await http.SendAsync(Estado(vehiculo.Id, "listo", UsuarioTaller, this));

        var entregado = await http.SendAsync(Estado(vehiculo.Id, "entregado", UsuarioTaller, this));

        Assert.False((await entregado.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avisado").GetBoolean());
        Assert.Single(await Avisos(contacto.Telefono));   // solo el de "listo"
        var cerrada = Assert.Single(await Ordenes(vehiculo.Id));
        Assert.Equal("entregado", cerrada.Estado);
        Assert.False(cerrada.Abierta);

        // Entregar de nuevo, sin orden abierta: 409.
        Assert.Equal(HttpStatusCode.Conflict, (await http.SendAsync(Estado(vehiculo.Id, "entregado", UsuarioTaller, this))).StatusCode);

        // Vuelve al taller: orden nueva.
        Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(Estado(vehiculo.Id, "recibido", UsuarioTaller, this))).StatusCode);
        var ordenes = await Ordenes(vehiculo.Id);
        Assert.Equal(2, ordenes.Count);
        Assert.Single(ordenes, o => o.Abierta);
    }

    [Fact]
    public async Task Repetir_el_mismo_estado_no_vuelve_a_avisar_y_cambiarlo_si()
    {
        var (contacto, vehiculo) = await Escenario(ventana: true);
        var http = Cliente();
        await http.SendAsync(Estado(vehiculo.Id, "en_diagnostico", UsuarioTaller, this));

        var repetido = await http.SendAsync(Estado(vehiculo.Id, "en_diagnostico", UsuarioTaller, this));
        var jsonRepetido = await repetido.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(jsonRepetido.GetProperty("cambio").GetBoolean());
        Assert.Single(await Avisos(contacto.Telefono));

        await http.SendAsync(Estado(vehiculo.Id, "esperando_repuesto", UsuarioTaller, this));
        Assert.Equal(2, (await Avisos(contacto.Telefono)).Count);
        var orden = Assert.Single(await Ordenes(vehiculo.Id));
        Assert.Equal("esperando_repuesto", orden.Estado);
        Assert.NotNull(orden.AvisadoEn);
    }

    [Fact]
    public async Task Dos_cambios_a_la_vez_dejan_una_sola_orden_abierta()
    {
        var (_, vehiculo) = await Escenario(ventana: true);
        var http = Cliente();

        var rs = await Task.WhenAll(
            http.SendAsync(Estado(vehiculo.Id, "recibido", UsuarioTaller, this)),
            http.SendAsync(Estado(vehiculo.Id, "en_diagnostico", UsuarioTaller, this)));

        Assert.All(rs, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Single(await Ordenes(vehiculo.Id), o => o.Abierta);
    }

    [Fact]
    public async Task Estado_invalido_responde_400_y_un_vehiculo_de_otro_negocio_404()
    {
        var (_, propio) = await Escenario(ventana: true);
        var (_, ajeno) = await Escenario(ventana: true, negocioId: AppDbContext.ClubId);
        var http = Cliente();

        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Estado(propio.Id, "volando", UsuarioTaller, this))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.SendAsync(Estado(ajeno.Id, "listo", UsuarioTaller, this))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.SendAsync(Estado(Guid.NewGuid(), "listo", UsuarioTaller, this))).StatusCode);
        Assert.Empty(await Ordenes(ajeno.Id));
        Assert.Empty(await Ordenes(propio.Id));
    }

    [Fact]
    public async Task Caso4_buscar_una_patente_inexistente_devuelve_vacio_y_se_puede_crear_con_cliente_nuevo()
    {
        var http = Cliente();
        var vacia = await (await http.SendAsync(Pedido(HttpMethod.Get, "/api/taller/vehiculos?buscar=ZZ999ZZ", Token(UsuarioTaller))))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.Empty(vacia.EnumerateArray());

        var telefono = "5491100031" + Random.Shared.Next(1000, 9999);
        _telefonos.Add(telefono);
        var crear = await http.SendAsync(Pedido(HttpMethod.Post, "/api/taller/vehiculos", Token(UsuarioTaller),
            new { patente = "zz 999 zz", telefono, nombre = "Cliente Nuevo", marca = "Ford", modelo = "Fiesta", anio = 2015, km = 118000 }));

        Assert.Equal(HttpStatusCode.Created, crear.StatusCode);
        var json = await crear.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ZZ999ZZ", json.GetProperty("patente").GetString());
        Assert.True(json.GetProperty("contactoNuevo").GetBoolean());
        _contactos.Add(json.GetProperty("contactoId").GetGuid());

        await using (var db = postgres.CrearContexto())
        {
            var contacto = await db.Contactos.AsNoTracking().SingleAsync(c => c.Telefono == telefono && c.NegocioId == AppDbContext.TallerId);
            Assert.False(contacto.AceptaAvisos);   // el panel nunca da consentimiento
            var vehiculo = await db.Vehiculos.AsNoTracking().SingleAsync(v => v.Patente == "ZZ999ZZ");
            Assert.Equal((short)6, vehiculo.IntervaloMeses);   // del config del negocio
        }

        var encontrada = await (await http.SendAsync(Pedido(HttpMethod.Get, "/api/taller/vehiculos?buscar=zz999", Token(UsuarioTaller))))
            .Content.ReadFromJsonAsync<JsonElement>();
        var fila = Assert.Single(encontrada.EnumerateArray());
        Assert.Equal("Cliente Nuevo", fila.GetProperty("cliente").GetProperty("nombre").GetString());
        Assert.Equal(JsonValueKind.Null, fila.GetProperty("orden").ValueKind);

        var porNombre = await (await http.SendAsync(Pedido(HttpMethod.Get, "/api/taller/vehiculos?buscar=cliente%20nuevo", Token(UsuarioTaller))))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.Single(porNombre.EnumerateArray());
    }

    [Fact]
    public async Task Crear_con_datos_invalidos_o_patente_repetida_responde_400_o_409()
    {
        var (contacto, vehiculo) = await Escenario(ventana: false);
        var http = Cliente();

        async Task<HttpStatusCode> Crear(object cuerpo) => (await http.SendAsync(Pedido(HttpMethod.Post, "/api/taller/vehiculos", Token(UsuarioTaller), cuerpo))).StatusCode;

        Assert.Equal(HttpStatusCode.Conflict, await Crear(new { patente = vehiculo.Patente.ToLowerInvariant(), telefono = contacto.Telefono }));
        Assert.Equal(HttpStatusCode.BadRequest, await Crear(new { patente = "A", telefono = contacto.Telefono }));
        Assert.Equal(HttpStatusCode.BadRequest, await Crear(new { patente = "QQ111QQ", telefono = "123" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Crear(new { patente = "QQ111QQ", telefono = contacto.Telefono, anio = 1800 }));
        Assert.Equal(HttpStatusCode.BadRequest, await Crear(new { patente = "QQ111QQ", telefono = contacto.Telefono, km = -5 }));
        Assert.Equal(HttpStatusCode.BadRequest, await Crear(new { patente = "QQ111QQ", telefono = contacto.Telefono, intervaloMeses = 0 }));
    }

    [Fact]
    public async Task Registrar_service_actualiza_fecha_y_km_y_respeta_el_negocio()
    {
        var (_, vehiculo) = await Escenario(ventana: false);
        var (_, ajeno) = await Escenario(ventana: false, negocioId: AppDbContext.ClubId);
        var http = Cliente();

        var r = await http.SendAsync(Pedido(HttpMethod.Post, $"/api/taller/vehiculos/{vehiculo.Id}/service", Token(UsuarioTaller), new { fecha = "2026-12-01", km = 61000 }));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        await using (var db = postgres.CrearContexto())
        {
            var guardado = await db.Vehiculos.AsNoTracking().SingleAsync(v => v.Id == vehiculo.Id);
            Assert.Equal(new DateOnly(2026, 12, 1), guardado.UltimoService);
            Assert.Equal(61000, guardado.Km);
        }

        // Sin cuerpo: hoy, y el km no cambia.
        Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(Pedido(HttpMethod.Post, $"/api/taller/vehiculos/{vehiculo.Id}/service", Token(UsuarioTaller)))).StatusCode);
        await using (var db = postgres.CrearContexto())
        {
            var guardado = await db.Vehiculos.AsNoTracking().SingleAsync(v => v.Id == vehiculo.Id);
            Assert.True(guardado.UltimoService >= DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));
            Assert.Equal(61000, guardado.Km);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pedido(HttpMethod.Post, $"/api/taller/vehiculos/{vehiculo.Id}/service", Token(UsuarioTaller), new { fecha = "2999-01-01" }))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.SendAsync(Pedido(HttpMethod.Post, $"/api/taller/vehiculos/{ajeno.Id}/service", Token(UsuarioTaller), new { km = 1 }))).StatusCode);
    }

    private static StringContent Csv(string texto) => new(texto, System.Text.Encoding.UTF8, "text/csv");

    private async Task<JsonElement> Importar(string csv, Guid usuario)
    {
        var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/taller/vehiculos/importar") { Content = Csv(csv) };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(usuario));
        var r = await Cliente().SendAsync(pedido);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task Registrar(params string[] telefonos)
    {
        await using var db = postgres.CrearContexto();
        _contactos.AddRange(await db.Contactos.Where(c => c.NegocioId == AppDbContext.TallerId && telefonos.Contains(c.Telefono)).Select(c => c.Id).ToListAsync());
        _telefonos.AddRange(telefonos);
    }

    [Fact]
    public async Task Importar_crea_vehiculos_y_clientes_sin_consentimiento_e_informa_las_rechazadas_sin_datos_personales()
    {
        var csv = "patente;telefono;nombre;marca;modelo;anio;km;ultimo_service\n" +
                  "IM 001-AA;+54 9 11 0004-0001;Cliente Inventado Uno;Fiat;Cronos;2021;45000;2026-03-15\n" +
                  "IM002AA;5491100040001;;Ford;Ka;;;15/02/2026\n" +          // mismo cliente, sin nombre: reutiliza el contacto
                  "XX;5491100040002;Sin Patente;;;;;\n" +                    // patente inválida
                  "IM003AA;123;Sin Telefono;;;;;\n" +                        // teléfono inválido
                  "IM004AA;5491100040003;Anio Malo;;;1800;;\n" +
                  "IM005AA;5491100040003;Fecha Mala;;;;;2026-13-40\n" +
                  "IM001AA;5491100040004;Repetida;;;;;\n";                   // patente repetida en el archivo

        var r = await Importar(csv, UsuarioTaller);
        await Registrar("5491100040001", "5491100040002", "5491100040003", "5491100040004");

        Assert.Equal(2, r.GetProperty("creados").GetInt32());
        Assert.Equal(0, r.GetProperty("yaExistian").GetInt32());
        var rechazadas = r.GetProperty("rechazadas").EnumerateArray().ToList();
        Assert.Equal([4, 5, 6, 7, 8], rechazadas.Select(x => x.GetProperty("fila").GetInt32()));
        var respuesta = r.GetRawText();
        Assert.DoesNotContain("5491100040", respuesta);
        Assert.DoesNotContain("Inventado", respuesta);
        Assert.DoesNotContain("Anio Malo", respuesta);

        await using var db = postgres.CrearContexto();
        var contacto = await db.Contactos.AsNoTracking().SingleAsync(c => c.NegocioId == AppDbContext.TallerId && c.Telefono == "5491100040001");
        Assert.False(contacto.AceptaAvisos);
        Assert.Null(contacto.AceptaAvisosEn);
        Assert.Equal("Cliente Inventado Uno", contacto.Nombre);
        var vehiculos = await db.Vehiculos.AsNoTracking().Where(v => v.ContactoId == contacto.Id).OrderBy(v => v.Patente).ToListAsync();
        Assert.Equal(["IM001AA", "IM002AA"], vehiculos.Select(v => v.Patente));
        Assert.Equal((short)2021, vehiculos[0].Anio);
        Assert.Equal(45000, vehiculos[0].Km);
        Assert.Equal(new DateOnly(2026, 3, 15), vehiculos[0].UltimoService);
        Assert.Equal(new DateOnly(2026, 2, 15), vehiculos[1].UltimoService);
        Assert.False(await db.Contactos.AnyAsync(c => c.NegocioId == AppDbContext.TallerId && c.Telefono == "5491100040003"));
    }

    [Fact]
    public async Task Importar_no_toca_vehiculos_ni_clientes_que_ya_existen_y_no_da_consentimiento()
    {
        var (contacto, vehiculo) = await Escenario(ventana: false, aceptaAvisos: false);
        var csv = $"patente,telefono,nombre,marca,km\n{vehiculo.Patente},{contacto.Telefono},Otro Nombre,Renault,1\nIM010AA,{contacto.Telefono},Otro Nombre,Peugeot,2000\n";

        var r = await Importar(csv, UsuarioTaller);

        Assert.Equal(1, r.GetProperty("creados").GetInt32());
        Assert.Equal(1, r.GetProperty("yaExistian").GetInt32());
        Assert.Empty(r.GetProperty("rechazadas").EnumerateArray());
        await using var db = postgres.CrearContexto();
        var igual = await db.Vehiculos.AsNoTracking().SingleAsync(v => v.Id == vehiculo.Id);
        Assert.Equal("Fiat", igual.Marca);
        Assert.Equal(50000, igual.Km);
        var cliente = await db.Contactos.AsNoTracking().SingleAsync(c => c.Id == contacto.Id);
        Assert.False(cliente.AceptaAvisos);
        Assert.NotEqual("Otro Nombre", cliente.Nombre);
        var nuevo = await db.Vehiculos.AsNoTracking().SingleAsync(v => v.Patente == "IM010AA" && v.NegocioId == AppDbContext.TallerId);
        Assert.Equal(contacto.Id, nuevo.ContactoId);
    }

    [Fact]
    public async Task Importar_valida_el_archivo_y_el_acceso()
    {
        var http = Cliente();
        HttpRequestMessage Pide(string? token, string csv)
        {
            var p = new HttpRequestMessage(HttpMethod.Post, "/api/taller/vehiculos/importar") { Content = Csv(csv) };
            if (token is not null) p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return p;
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pide(null, "patente,telefono\n"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(Pide(Token(UsuarioClub), "patente,telefono\n"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pide(Token(UsuarioTaller), ""))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pide(Token(UsuarioTaller), "telefono,nombre\n5491100040009,Ana"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pide(Token(UsuarioTaller), "patente,nombre\nIM020AA,Ana"))).StatusCode);
        var muchas = "patente,telefono\n" + string.Concat(Enumerable.Repeat("IM030AA,5491100040010\n", 1001));
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pide(Token(UsuarioTaller), muchas))).StatusCode);
        var grande = "patente,telefono\n" + new string('x', 513 * 1024);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await http.SendAsync(Pide(Token(UsuarioTaller), grande))).StatusCode);
    }
}
