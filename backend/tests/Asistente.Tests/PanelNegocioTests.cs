using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Alertas;
using Asistente.Api.Nucleo.IA;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Padel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Asistente.Tests;

/// <summary>
/// A-05: negocio, equipo, contactos, importación CSV e inicio (A2, A6 importación, A9). Tokens firmados con una clave de
/// prueba inventada (como en PanelAutenticacionTests). Todos los teléfonos y nombres son inventados.
/// </summary>
[Collection("postgres")]
public class PanelNegocioTests(PostgresFixture postgres) : IAsyncLifetime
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
    private string _infoOriginalClub = "{}";
    private string _infoOriginalTaller = "{}";

    public async Task InitializeAsync()
    {
        await using var db = postgres.CrearContexto();
        _infoOriginalClub = (await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.ClubId)).Info;
        _infoOriginalTaller = (await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.TallerId)).Info;
        await db.Staff.Where(s => s.Id == StaffClub).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, UsuarioClub));
        await db.Staff.Where(s => s.Id == StaffTaller).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, UsuarioTaller));
        db.Staff.Add(new Staff { Id = _staffClub2, NegocioId = AppDbContext.ClubId, Nombre = "Segunda Persona", Rol = "staff", UsuarioId = UsuarioClub2, RecibeAlertas = false });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Contactos.Where(c => _contactos.Contains(c.Id) || _telefonos.Contains(c.Telefono)).ExecuteDeleteAsync();
        await db.Mensajes.Where(m => _telefonos.Contains(m.Telefono)).ExecuteDeleteAsync();
        await db.Staff.Where(s => s.Id == _staffClub2).ExecuteDeleteAsync();
        await db.Staff.Where(s => s.Id == StaffClub || s.Id == StaffTaller).ExecuteUpdateAsync(s => s.SetProperty(x => x.UsuarioId, (Guid?)null));
        var club = _infoOriginalClub;
        var taller = _infoOriginalTaller;
        await db.Negocios.Where(n => n.Id == AppDbContext.ClubId).ExecuteUpdateAsync(n => n.SetProperty(x => x.Info, club));
        await db.Negocios.Where(n => n.Id == AppDbContext.TallerId).ExecuteUpdateAsync(n => n.SetProperty(x => x.Info, taller));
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

    private static HttpRequestMessage Pedido(HttpMethod metodo, string ruta, string? token, HttpContent? contenido = null)
    {
        var p = new HttpRequestMessage(metodo, ruta) { Content = contenido };
        if (token is not null) p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return p;
    }

    private static StringContent Csv(string texto) => new(texto, Encoding.UTF8, "text/csv");

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private async Task<Contacto> NuevoContacto(Guid negocioId, string telefono, bool acepta = false, DateTime? baja = null, string? nombre = "Persona de Prueba")
    {
        var c = new Contacto
        {
            Id = Guid.NewGuid(), NegocioId = negocioId, Telefono = telefono, Nombre = nombre,
            AceptaAvisos = acepta, AceptaAvisosEn = acepta ? DateTime.UtcNow : null, BajaEn = baja, CreadoEn = DateTime.UtcNow
        };
        await using var db = postgres.CrearContexto();
        db.Contactos.Add(c);
        await db.SaveChangesAsync();
        _contactos.Add(c.Id);
        _telefonos.Add(telefono);
        return c;
    }

    // ---------- Mi negocio (A9) ----------

    [Fact]
    public async Task Negocio_sin_token_da_401_y_cada_usuario_ve_solo_el_suyo()
    {
        var http = Cliente();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/negocio", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/staff", null))).StatusCode);

        var club = await Json(await http.SendAsync(Pedido(HttpMethod.Get, "/api/negocio", Token(UsuarioClub))));
        Assert.Equal("Club de Prueba", club.GetProperty("nombre").GetString());
        Assert.Equal("padel", club.GetProperty("tipo").GetString());
        Assert.Equal(JsonValueKind.Object, club.GetProperty("info").ValueKind);

        var taller = await Json(await http.SendAsync(Pedido(HttpMethod.Get, "/api/negocio", Token(UsuarioTaller))));
        Assert.Equal("Taller de Prueba", taller.GetProperty("nombre").GetString());

        // El staff (no dueño) también puede ver el negocio.
        Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/negocio", Token(UsuarioClub2)))).StatusCode);
    }

    [Fact]
    public async Task Dueno_edita_la_info_y_queda_guardada_para_la_proxima_respuesta()
    {
        var http = Cliente();
        var nueva = """{"direccion":"Calle Inventada 123","horario":{"lun":"09:00-23:00"},"preguntas_frecuentes":[{"p":"¿Hay estacionamiento?","r":"Sí."}]}""";
        var r = await http.SendAsync(Pedido(HttpMethod.Put, "/api/negocio/info", Token(UsuarioClub), new StringContent(nueva, Encoding.UTF8, "application/json")));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        // El asistente lee negocios.info de la base en cada respuesta: acá se verifica lo guardado.
        await using var db = postgres.CrearContexto();
        var guardado = (await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.ClubId)).Info;
        using var doc = JsonDocument.Parse(guardado);
        Assert.Equal("Calle Inventada 123", doc.RootElement.GetProperty("direccion").GetString());

        var ver = await Json(await http.SendAsync(Pedido(HttpMethod.Get, "/api/negocio", Token(UsuarioClub))));
        Assert.Equal("Calle Inventada 123", ver.GetProperty("info").GetProperty("direccion").GetString());

        // No tocó el otro negocio.
        Assert.Equal(_infoOriginalTaller, (await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.TallerId)).Info);
    }

    [Fact]
    public async Task Staff_no_dueno_no_puede_editar_la_info_y_no_se_guarda_nada()
    {
        var http = Cliente();
        var r = await http.SendAsync(Pedido(HttpMethod.Put, "/api/negocio/info", Token(UsuarioClub2),
            new StringContent("""{"direccion":"No debería guardarse"}""", Encoding.UTF8, "application/json")));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);

        await using var db = postgres.CrearContexto();
        Assert.Equal(_infoOriginalClub, (await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.ClubId)).Info);
    }

    [Fact]
    public async Task La_info_tiene_que_ser_un_objeto_json_y_sin_token_da_401()
    {
        var http = Cliente();
        var json = (string t) => new StringContent(t, Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pedido(HttpMethod.Put, "/api/negocio/info", Token(UsuarioClub), json("[1,2]")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pedido(HttpMethod.Put, "/api/negocio/info", Token(UsuarioClub), json("\"hola\"")))).StatusCode);
        var enorme = "{\"x\":\"" + new string('a', 25_000) + "\"}";
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pedido(HttpMethod.Put, "/api/negocio/info", Token(UsuarioClub), json(enorme)))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Put, "/api/negocio/info", null, json("{}")))).StatusCode);

        await using var db = postgres.CrearContexto();
        Assert.Equal(_infoOriginalClub, (await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.ClubId)).Info);
    }

    [Fact]
    public async Task Staff_lista_solo_al_equipo_del_propio_negocio_con_quien_recibe_alertas()
    {
        var http = Cliente();
        var club = await Json(await http.SendAsync(Pedido(HttpMethod.Get, "/api/staff", Token(UsuarioClub))));
        var nombres = club.EnumerateArray().Select(s => s.GetProperty("nombre").GetString()).ToList();
        Assert.Contains("Staff Club Prueba", nombres);
        Assert.Contains("Segunda Persona", nombres);
        Assert.DoesNotContain("Staff Taller Prueba", nombres);

        var segunda = club.EnumerateArray().Single(s => s.GetProperty("nombre").GetString() == "Segunda Persona");
        Assert.False(segunda.GetProperty("recibeAlertas").GetBoolean());
        Assert.Equal("staff", segunda.GetProperty("rol").GetString());

        var taller = await Json(await http.SendAsync(Pedido(HttpMethod.Get, "/api/staff", Token(UsuarioTaller))));
        Assert.DoesNotContain(taller.EnumerateArray(), s => s.GetProperty("nombre").GetString() == "Segunda Persona");
    }

    private class ChatQueGuardaElPrompt : IChatClient
    {
        public List<string> Sistemas { get; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default)
        {
            Sistemas.Add(messages.First().Text);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private class AlertasQueNoHacenNada : IAlertasStaff
    {
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct) => Task.CompletedTask;
    }

    /// <summary>Procesa un mensaje como lo hace ProcesadorMensajes: scope nuevo y negocio leído de la base en ese momento.</summary>
    private async Task<string> ResponderComoElProcesador(ChatQueGuardaElPrompt chat, string telefono)
    {
        await using var db = postgres.CrearContexto();
        var reloj = TimeProvider.System;
        var wa = new ClienteWhatsApp(db, new HttpClient(), Options.Create(new OpcionesWhatsApp { Modo = "simulado" }), reloj, NullLogger<ClienteWhatsApp>.Instance);
        var alertas = new AlertasQueNoHacenNada();
        var config = new ConfigurationBuilder().Build();
        var derivador = new DerivadorAHumano(db, wa, alertas, config, reloj);
        var ia = new ConversadorIA(db, wa, derivador, new ServiceCollection().AddSingleton<IChatClient>(chat).BuildServiceProvider(),
            [new VerticalPadel(new ToolsPadel(db, alertas, config, reloj))],
            Options.Create(new OpcionesIA { Proveedor = "anthropic", Modelo = "modelo-configurado" }), reloj, NullLogger<ConversadorIA>.Instance);

        var mensaje = new Mensaje
        {
            NegocioId = AppDbContext.ClubId, Telefono = telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto",
            Contenido = JsonSerializer.Serialize(new { texto = "¿A qué hora abren?" }), CreadoEn = DateTime.UtcNow
        };
        db.Mensajes.Add(mensaje);
        await db.SaveChangesAsync();

        var cargado = await db.Mensajes.Include(m => m.Negocio).SingleAsync(m => m.Id == mensaje.Id);
        var contacto = await db.Contactos.SingleAsync(c => c.NegocioId == AppDbContext.ClubId && c.Telefono == telefono);
        await ia.Responder(cargado.Negocio!, contacto, cargado, CancellationToken.None);
        return chat.Sistemas[^1];
    }

    // A-11: "un cambio de horario se refleja en la siguiente respuesta del asistente"
    [Fact]
    public async Task Un_cambio_de_horario_hecho_por_el_dueno_llega_a_la_siguiente_respuesta_y_a_las_validaciones_del_turno()
    {
        var telefono = "5491100077050";
        var contacto = await NuevoContacto(AppDbContext.ClubId, telefono);
        var chat = new ChatQueGuardaElPrompt();
        Assert.Contains("08:00-24:00", await ResponderComoElProcesador(chat, telefono)); // antes del cambio

        var http = Cliente();
        var nueva = """{"direccion":"Calle Inventada 123","horario":{"lun-vie":"10:00-12:00","sab-dom":"10:00-12:00"},"duracion_turno_min":90,"canchas":["Cancha 1"]}""";
        var r = await http.SendAsync(Pedido(HttpMethod.Put, "/api/negocio/info", Token(UsuarioClub), new StringContent(nueva, Encoding.UTF8, "application/json")));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        // La siguiente respuesta ya lleva el horario nuevo y no el viejo.
        var prompt = await ResponderComoElProcesador(chat, telefono);
        Assert.Contains("10:00-12:00", prompt);
        Assert.DoesNotContain("08:00-24:00", prompt);

        // Y crear_solicitud_turno valida contra el horario nuevo: a las 20:00 ya está cerrado.
        await using var db = postgres.CrearContexto();
        var alertas = new AlertasQueNoHacenNada();
        var tools = new ToolsPadel(db, alertas, new ConfigurationBuilder().Build(), TimeProvider.System);
        var negocio = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.ClubId);
        var lunes = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14));
        while (lunes.DayOfWeek != DayOfWeek.Monday) lunes = lunes.AddDays(1);
        var resultado = await tools.CrearSolicitud(negocio, contacto, lunes.ToString("yyyy-MM-dd"), "20:00", 4, null, CancellationToken.None);
        Assert.Contains("cerrado", resultado);
        Assert.Contains("10:00-12:00", resultado);
    }

    // ---------- Contactos e importación CSV (A6) ----------

    [Fact]
    public async Task Contactos_lista_solo_los_del_propio_negocio()
    {
        var propio = await NuevoContacto(AppDbContext.ClubId, "5491100077001", nombre: "Propio Inventado");
        var ajeno = await NuevoContacto(AppDbContext.TallerId, "5491100077002", nombre: "Ajeno Inventado");
        var http = Cliente();

        var club = await Json(await http.SendAsync(Pedido(HttpMethod.Get, "/api/contactos", Token(UsuarioClub))));
        var ids = club.EnumerateArray().Select(c => c.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(propio.Id, ids);
        Assert.DoesNotContain(ajeno.Id, ids);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/contactos", null))).StatusCode);
    }

    [Fact]
    public async Task Importar_padel_rechaza_filas_sin_consentimiento_y_nunca_marca_acepta_avisos()
    {
        _telefonos.AddRange(["5491100066001", "5491100066002", "5491100066003", "5491100066005"]);
        var csv = string.Join("\n",
            "Teléfono,Nombre,Acepta avisos",
            "5491100066001,Ana Inventada,sí",
            "+54 9 11 0006-6002,Beto Inventado,SI",
            "5491100066003,Carla Inventada,no",
            "5491100066004,Dani Inventado,",
            "123,Eva Inventada,si",
            "\"5491100066005\",\"Fede, Inventado\",si",
            "5491100066001,Repetida,si");

        var http = Cliente();
        var r = await http.SendAsync(Pedido(HttpMethod.Post, "/api/contactos/importar", Token(UsuarioClub), Csv(csv)));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var resultado = await Json(r);

        Assert.Equal(3, resultado.GetProperty("creados").GetInt32());   // 66001, 66002, 66005
        Assert.Equal(0, resultado.GetProperty("yaExistian").GetInt32());
        var filas = resultado.GetProperty("rechazadas").EnumerateArray().Select(x => x.GetProperty("fila").GetInt32()).ToList();
        Assert.Equal([4, 5, 6, 8], filas);

        // El resultado no repite datos personales.
        Assert.DoesNotContain("Inventad", resultado.GetRawText());

        await using var db = postgres.CrearContexto();
        var creados = await db.Contactos.AsNoTracking().Where(c => _telefonos.Contains(c.Telefono)).ToListAsync();
        Assert.Equal(3, creados.Count);
        Assert.All(creados, c =>
        {
            Assert.Equal(AppDbContext.ClubId, c.NegocioId);
            Assert.False(c.AceptaAvisos);          // el consentimiento solo lo da el cliente por WhatsApp
            Assert.Null(c.AceptaAvisosEn);
        });
        Assert.Contains(creados, c => c.Telefono == "5491100066002" && c.Nombre == "Beto Inventado");
        Assert.Contains(creados, c => c.Telefono == "5491100066005" && c.Nombre == "Fede, Inventado");
        _contactos.AddRange(creados.Select(c => c.Id));
    }

    [Fact]
    public async Task Importar_no_toca_a_los_que_ya_existen_ni_su_consentimiento_o_baja()
    {
        var consintio = await NuevoContacto(AppDbContext.ClubId, "5491100055001", acepta: true, nombre: "Nombre Original");
        var baja = await NuevoContacto(AppDbContext.ClubId, "5491100055002", acepta: false, baja: DateTime.UtcNow.AddDays(-2));
        // El mismo teléfono en otro negocio no cuenta como existente.
        await NuevoContacto(AppDbContext.TallerId, "5491100055003");
        _telefonos.Add("5491100055003");

        var csv = "telefono;nombre;acepta_avisos\n5491100055001;Nombre Nuevo;si\n5491100055002;Otro;si\n5491100055003;Tercero;si\n";
        var http = Cliente();
        var resultado = await Json(await http.SendAsync(Pedido(HttpMethod.Post, "/api/contactos/importar", Token(UsuarioClub), Csv(csv))));
        Assert.Equal(1, resultado.GetProperty("creados").GetInt32());
        Assert.Equal(2, resultado.GetProperty("yaExistian").GetInt32());

        await using var db = postgres.CrearContexto();
        var a = await db.Contactos.AsNoTracking().SingleAsync(c => c.Id == consintio.Id);
        Assert.Equal("Nombre Original", a.Nombre);
        Assert.True(a.AceptaAvisos);
        var b = await db.Contactos.AsNoTracking().SingleAsync(c => c.Id == baja.Id);
        Assert.False(b.AceptaAvisos);
        Assert.NotNull(b.BajaEn);
        _contactos.AddRange(await db.Contactos.Where(c => c.Telefono == "5491100055003").Select(c => c.Id).ToListAsync());
    }

    [Fact]
    public async Task Importar_valida_columnas_y_tamano_y_exige_login()
    {
        var http = Cliente();
        var token = Token(UsuarioClub);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Post, "/api/contactos/importar", null, Csv("telefono\n1")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pedido(HttpMethod.Post, "/api/contactos/importar", token, Csv("")))).StatusCode);
        // Pádel exige la columna de consentimiento.
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pedido(HttpMethod.Post, "/api/contactos/importar", token, Csv("telefono,nombre\n5491100044001,Ana")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(Pedido(HttpMethod.Post, "/api/contactos/importar", token, Csv("nombre,acepta_avisos\nAna,si")))).StatusCode);
        var grande = "telefono,acepta_avisos\n" + new string('x', 600 * 1024);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await http.SendAsync(Pedido(HttpMethod.Post, "/api/contactos/importar", token, Csv(grande)))).StatusCode);

        await using var db = postgres.CrearContexto();
        Assert.False(await db.Contactos.AnyAsync(c => c.Telefono == "5491100044001"));
    }

    [Fact]
    public async Task Importar_en_taller_solo_pide_telefono_y_tampoco_marca_consentimiento()
    {
        _telefonos.Add("5491100033001");
        var http = Cliente();
        var r = await http.SendAsync(Pedido(HttpMethod.Post, "/api/contactos/importar", Token(UsuarioTaller), Csv("telefono,nombre\n5491100033001,Gus Inventado\n12,Mala")));
        var resultado = await Json(r);
        Assert.Equal(1, resultado.GetProperty("creados").GetInt32());
        Assert.Single(resultado.GetProperty("rechazadas").EnumerateArray());

        await using var db = postgres.CrearContexto();
        var c = await db.Contactos.AsNoTracking().SingleAsync(x => x.Telefono == "5491100033001");
        Assert.Equal(AppDbContext.TallerId, c.NegocioId);
        Assert.False(c.AceptaAvisos);
        _contactos.Add(c.Id);
    }

    [Theory]
    [InlineData("5491112345678", "5491112345678")]
    [InlineData("+54 9 11 1234-5678", "5491112345678")]
    [InlineData("(54) 9 11 1234.5678", "5491112345678")]
    [InlineData("1112345678", null)]            // sin código de país
    [InlineData("011 1234 5678", null)]
    [InlineData("54911abc5678", null)]
    [InlineData("", null)]
    [InlineData("1234567890123456", null)]      // más de 15 dígitos
    public void Telefono_se_normaliza_o_se_rechaza(string entrada, string? esperado) =>
        Assert.Equal(esperado, Asistente.Api.Panel.ContactosPanel.NormalizarTelefono(entrada));

    // ---------- Inicio (A2) ----------

    [Fact]
    public async Task Inicio_cuenta_pendientes_y_numeros_de_la_semana_solo_del_propio_negocio()
    {
        var http = Cliente();
        var antes = await Json(await http.SendAsync(Pedido(HttpMethod.Get, "/api/inicio", Token(UsuarioClub))));
        var antesTaller = await Json(await http.SendAsync(Pedido(HttpMethod.Get, "/api/inicio", Token(UsuarioTaller))));

        var derivadaSinResponder = await NuevoContacto(AppDbContext.ClubId, "5491100022001");
        var derivadaRespondida = await NuevoContacto(AppDbContext.ClubId, "5491100022002");
        var noDerivada = await NuevoContacto(AppDbContext.ClubId, "5491100022003");
        var ahora = DateTime.UtcNow;
        await using (var db = postgres.CrearContexto())
        {
            await db.Contactos.Where(c => c.Id == derivadaSinResponder.Id || c.Id == derivadaRespondida.Id)
                .ExecuteUpdateAsync(c => c.SetProperty(x => x.PausadoHasta, ahora.AddHours(1)));
            db.Mensajes.AddRange(
                Msg(derivadaSinResponder, "cliente", ahora.AddMinutes(-10)),
                Msg(derivadaRespondida, "cliente", ahora.AddMinutes(-20)),
                Msg(derivadaRespondida, "persona", ahora.AddMinutes(-5)),
                Msg(noDerivada, "cliente", ahora.AddMinutes(-9)),
                Msg(noDerivada, "bot", ahora.AddMinutes(-8)),
                Msg(derivadaSinResponder, "bot", ahora.AddMinutes(-9)));
            db.Solicitudes.AddRange(
                Pedido(noDerivada, "pendiente", null),
                Pedido(noDerivada, "confirmada", ahora),
                Pedido(noDerivada, "rechazada", ahora),
                Pedido(derivadaSinResponder, "confirmada", ahora.AddDays(-10), creada: ahora.AddDays(-11)));
            db.TurnosLiberados.AddRange(
                Turno("ofrecido", ahora), Turno("tomado", ahora), Turno("borrador", ahora), Turno("tomado", ahora.AddDays(-10)));
            // Mismo trabajo en el taller: no tiene que aparecer en el club.
            var deTaller = await NuevoContacto(AppDbContext.TallerId, "5491100022004");
            db.Solicitudes.Add(Pedido(deTaller, "pendiente", null));
            await db.SaveChangesAsync();
        }

        var despues = await Json(await http.SendAsync(Pedido(HttpMethod.Get, "/api/inicio", Token(UsuarioClub))));
        int Delta(Func<JsonElement, int> f) => f(despues) - f(antes);
        Assert.Equal("padel", despues.GetProperty("tipo").GetString());
        Assert.Equal(1, Delta(j => j.GetProperty("pendientes").GetProperty("pedidosDeTurno").GetInt32()));
        Assert.Equal(1, Delta(j => j.GetProperty("pendientes").GetProperty("conversacionesSinResponder").GetInt32()));
        Assert.Equal(2, Delta(j => j.GetProperty("semana").GetProperty("conversacionesAtendidas").GetInt32()));
        Assert.Equal(3, Delta(j => j.GetProperty("semana").GetProperty("pedidos").GetProperty("creados").GetInt32()));
        Assert.Equal(1, Delta(j => j.GetProperty("semana").GetProperty("pedidos").GetProperty("confirmados").GetInt32()));
        Assert.Equal(1, Delta(j => j.GetProperty("semana").GetProperty("pedidos").GetProperty("rechazados").GetInt32()));
        Assert.Equal(2, Delta(j => j.GetProperty("semana").GetProperty("padel").GetProperty("turnosOfrecidos").GetInt32()));
        Assert.Equal(1, Delta(j => j.GetProperty("semana").GetProperty("padel").GetProperty("turnosTomados").GetInt32()));

        // El taller solo suma lo suyo y no trae métricas de pádel.
        var despuesTaller = await Json(await http.SendAsync(Pedido(HttpMethod.Get, "/api/inicio", Token(UsuarioTaller))));
        Assert.Equal("taller", despuesTaller.GetProperty("tipo").GetString());
        Assert.Equal(1, despuesTaller.GetProperty("pendientes").GetProperty("pedidosDeTurno").GetInt32()
            - antesTaller.GetProperty("pendientes").GetProperty("pedidosDeTurno").GetInt32());
        Assert.Equal(JsonValueKind.Null, despuesTaller.GetProperty("semana").GetProperty("padel").ValueKind);

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(Pedido(HttpMethod.Get, "/api/inicio", null))).StatusCode);

        await using var limpio = postgres.CrearContexto();
        await limpio.Solicitudes.Where(s => _contactos.Contains(s.ContactoId)).ExecuteDeleteAsync();
        await limpio.TurnosLiberados.Where(t => t.Cancha == "Cancha Inicio Test").ExecuteDeleteAsync();
    }

    private static Mensaje Msg(Contacto c, string rol, DateTime cuando) => new()
    {
        NegocioId = c.NegocioId, Telefono = c.Telefono, Rol = rol, Tipo = "texto",
        Contenido = JsonSerializer.Serialize(new { texto = "mensaje de prueba" }), CreadoEn = cuando
    };

    private static Solicitud Pedido(Contacto c, string estado, DateTime? resuelto, DateTime? creada = null) => new()
    {
        Id = Guid.NewGuid(), NegocioId = c.NegocioId, ContactoId = c.Id, Estado = estado,
        CreadoEn = creada ?? DateTime.UtcNow, ResueltoEn = resuelto
    };

    private static Asistente.Api.Padel.TurnoLiberado Turno(string estado, DateTime creado) => new()
    {
        Id = Guid.NewGuid(), NegocioId = AppDbContext.ClubId, Cancha = "Cancha Inicio Test", Estado = estado,
        Fecha = DateOnly.FromDateTime(creado.AddDays(1)), Hora = new TimeOnly(20, 0), VenceEn = creado.AddDays(1), CreadoEn = creado
    };
}
