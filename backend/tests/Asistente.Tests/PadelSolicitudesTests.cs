using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Alertas;
using Asistente.Api.Nucleo.IA;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Padel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

/// <summary>
/// Casos 3, 4 y 5 de la spec 002 (pedido de turno) en modo simulado, con IChatClient falso. El reloj está fijo:
/// miércoles 2026-12-16 12:00 hora de Argentina. Que el modelo real junte los datos y pida confirmación se revisa
/// a mano cuando haya API key.
/// </summary>
[Collection("postgres")]
public class PadelSolicitudesTests(PostgresFixture postgres)
{
    private class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    private class ChatFalso(params Func<IList<ChatMessage>, ChatResponse>[] guion) : IChatClient
    {
        public List<List<ChatMessage>> Recibidos { get; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default)
        {
            var copia = messages.ToList();
            Recibidos.Add(copia);
            return Task.FromResult(guion[Math.Min(Recibidos.Count - 1, guion.Length - 1)](copia));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private class AlertasFalsas : IAlertasStaff
    {
        public List<(string Texto, string Link)> Enviadas { get; } = [];
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct) { Enviadas.Add((texto, linkPanel)); return Task.CompletedTask; }
    }

    private static readonly RelojFijo Reloj = new(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));

    private static ChatResponse Texto(string t) => new(new ChatMessage(ChatRole.Assistant, t));

    private static ChatResponse LlamaTool(string fecha, string hora, int jugadores, string? cancha = null) =>
        new(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("c1", ToolsPadel.NombreCrearSolicitud,
            new Dictionary<string, object?> { ["fecha"] = fecha, ["hora"] = hora, ["jugadores"] = jugadores, ["cancha"] = cancha })]));

    private static string ResultadoTool(IList<ChatMessage> msgs) =>
        msgs.SelectMany(m => m.Contents).OfType<FunctionResultContent>().Last().Result?.ToString() ?? "";

    private record Entorno(ConversadorIA Ia, ToolsPadel Tools, AlertasFalsas Alertas, Negocio Club, Contacto Contacto, Mensaje Mensaje);

    private async Task<Entorno> Crear(IChatClient chat, string texto)
    {
        var db = postgres.CrearContexto();
        var wa = new ClienteWhatsApp(db, new HttpClient(), Options.Create(new OpcionesWhatsApp { Modo = "simulado" }), Reloj, NullLogger<ClienteWhatsApp>.Instance);
        var alertas = new AlertasFalsas();
        var servicios = new ServiceCollection().AddSingleton(chat).BuildServiceProvider();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Panel:Url"] = "https://panel.prueba" }).Build();
        var derivador = new DerivadorAHumano(db, wa, alertas, config, Reloj);
        var tools = new ToolsPadel(db, alertas, config, Reloj);
        var ia = new ConversadorIA(db, wa, derivador, servicios, [new VerticalPadel(tools)],
            Options.Create(new OpcionesIA { Proveedor = "anthropic", Modelo = "modelo-configurado" }), Reloj, NullLogger<ConversadorIA>.Instance);

        var club = await db.Negocios.SingleAsync(n => n.Id == AppDbContext.ClubId);
        var telefono = "54911" + Random.Shared.NextInt64(10000000, 99999999);
        var contacto = new Contacto { NegocioId = club.Id, Telefono = telefono, CreadoEn = DateTime.UtcNow };
        db.Contactos.Add(contacto);
        var mensaje = new Mensaje
        {
            NegocioId = club.Id, Telefono = telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto",
            Contenido = JsonSerializer.Serialize(new { texto }), CreadoEn = Reloj.GetUtcNow().UtcDateTime.AddMinutes(-1)
        };
        db.Mensajes.Add(mensaje);
        await db.SaveChangesAsync();
        return new Entorno(ia, tools, alertas, club, contacto, mensaje);
    }

    private async Task<List<Solicitud>> SolicitudesDe(Guid contactoId)
    {
        await using var db = postgres.CrearContexto();
        return await db.Solicitudes.AsNoTracking().Where(s => s.ContactoId == contactoId).ToListAsync();
    }

    private async Task<List<string>> TextosBot(string telefono)
    {
        await using var db = postgres.CrearContexto();
        var mensajes = await db.Mensajes.AsNoTracking().Where(m => m.Telefono == telefono && m.Rol == "bot").ToListAsync();
        return mensajes.Select(m => m.Contenido).ToList();
    }

    [Fact]
    public void El_prompt_tiene_las_reglas_de_reserva_y_ya_no_dice_que_no_se_toman_pedidos()
    {
        var p = PromptPadel.Texto;
        Assert.DoesNotContain("No tomes pedidos", p);
        Assert.Contains("crear_solicitud_turno", p);
        Assert.Contains("repetí el pedido", p);
        Assert.Contains("confirme", p);
        Assert.Contains("Nunca digas que un turno está reservado", p);
    }

    [Fact]
    public async Task La_vertical_expone_crear_solicitud_turno()
    {
        var e = await Crear(new ChatFalso(_ => Texto("ok")), "hola");
        var vertical = new VerticalPadel(e.Tools);
        Assert.Contains(vertical.Tools(e.Club, e.Contacto), t => t.Name == "crear_solicitud_turno");
    }

    // Caso 3: "Quiero reservar mañana a las 9 para 4" -> junta datos, repite, confirma y crea la solicitud pendiente
    [Fact]
    public async Task Caso3_pedido_completo_confirmado_crea_solicitud_pendiente_alerta_al_staff_y_no_dice_reservado()
    {
        var chat = new ChatFalso(
            _ => LlamaTool("2026-12-17", "09:00", 4),
            msgs => Texto(ResultadoTool(msgs).Contains(ToolsPadel.TextoAlJugador) ? ToolsPadel.TextoAlJugador : "Error"));
        var e = await Crear(chat, "Sí, confirmo: mañana a las 9 para 4");

        await e.Ia.Responder(e.Club, e.Contacto, e.Mensaje, CancellationToken.None);

        var solicitud = Assert.Single(await SolicitudesDe(e.Contacto.Id));
        Assert.Equal("pendiente", solicitud.Estado);
        Assert.Equal(new DateOnly(2026, 12, 17), solicitud.Fecha);
        Assert.Equal(new TimeOnly(9, 0), solicitud.Hora);
        using var detalle = JsonDocument.Parse(solicitud.Detalle);
        Assert.Equal(4, detalle.RootElement.GetProperty("jugadores").GetInt32());

        var alerta = Assert.Single(e.Alertas.Enviadas);
        Assert.Contains($"#{solicitud.Numero}", alerta.Texto);
        Assert.Contains("09:00", alerta.Texto);
        Assert.StartsWith("https://panel.prueba", alerta.Link);

        var respuesta = Assert.Single(await TextosBot(e.Contacto.Telefono));
        Assert.Contains("Le paso tu pedido al club, te confirmo en breve", respuesta);
        Assert.DoesNotContain("reservado", respuesta, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Caso3_la_cancha_pedida_se_guarda_en_el_detalle_y_una_cancha_inexistente_se_rechaza()
    {
        var e = await Crear(new ChatFalso(_ => Texto("ok")), "hola");

        var mala = await e.Tools.CrearSolicitud(e.Club, e.Contacto, "2026-12-17", "20:00", 4, "Cancha 9", CancellationToken.None);
        Assert.Contains("No se creó", mala);
        Assert.Empty(await SolicitudesDe(e.Contacto.Id));

        var buena = await e.Tools.CrearSolicitud(e.Club, e.Contacto, "2026-12-17", "20:00", 4, "cancha 2", CancellationToken.None);
        Assert.Contains("pendiente", buena);
        var solicitud = Assert.Single(await SolicitudesDe(e.Contacto.Id));
        using var detalle = JsonDocument.Parse(solicitud.Detalle);
        Assert.Equal("Cancha 2", detalle.RootElement.GetProperty("cancha").GetString());
    }

    // Caso 4: "Reservame el lunes" (sin hora) -> pregunta la hora; si igual llegara a la tool sin hora, no se crea nada
    [Fact]
    public async Task Caso4_sin_hora_el_bot_pregunta_la_hora_y_la_tool_no_crea_nada_con_datos_incompletos()
    {
        var chat = new ChatFalso(msgs => Texto(msgs[0].Text.Contains("Si falta algo, preguntalo") ? "¿A qué hora querés el lunes?" : "Reservado"));
        var e = await Crear(chat, "Reservame el lunes");

        await e.Ia.Responder(e.Club, e.Contacto, e.Mensaje, CancellationToken.None);
        Assert.Contains("¿A qué hora", Assert.Single(await TextosBot(e.Contacto.Telefono)));
        Assert.Empty(await SolicitudesDe(e.Contacto.Id));

        var sinHora = await e.Tools.CrearSolicitud(e.Club, e.Contacto, "2026-12-21", "", 4, null, CancellationToken.None);
        var sinJugadores = await e.Tools.CrearSolicitud(e.Club, e.Contacto, "2026-12-21", "20:00", 0, null, CancellationToken.None);
        Assert.StartsWith("Error", sinHora);
        Assert.StartsWith("Error", sinJugadores);
        Assert.Empty(await SolicitudesDe(e.Contacto.Id));
        Assert.Empty(e.Alertas.Enviadas);
    }

    // Caso 5: pedido a las 3 de la mañana -> club cerrado, no crea solicitud
    [Fact]
    public async Task Caso5_pedido_fuera_del_horario_del_club_avisa_que_esta_cerrado_y_no_crea_solicitud()
    {
        var chat = new ChatFalso(
            _ => LlamaTool("2026-12-17", "03:00", 4),
            msgs => Texto(ResultadoTool(msgs).Contains("cerrado") ? "A esa hora el club está cerrado. ¿Probamos otra?" : "Listo"));
        var e = await Crear(chat, "Confirmo: mañana a las 3 de la mañana para 4");

        await e.Ia.Responder(e.Club, e.Contacto, e.Mensaje, CancellationToken.None);

        Assert.Contains("cerrado", Assert.Single(await TextosBot(e.Contacto.Telefono)));
        Assert.Empty(await SolicitudesDe(e.Contacto.Id));
        Assert.Empty(e.Alertas.Enviadas);
    }

    [Theory]
    [InlineData("2026-12-16", "11:00")]  // hoy, hora pasada
    [InlineData("2026-12-15", "20:00")]  // fecha pasada
    [InlineData("2026-12-17", "07:30")]  // antes de abrir (lun-vie 08:00)
    [InlineData("2026-12-17", "23:00")]  // el turno de 90 min terminaría después de las 24:00
    [InlineData("2026-12-19", "08:30")]  // sábado abre 09:00
    [InlineData("2026-12-19", "22:00")]  // sábado cierra 23:00, el turno terminaría 23:30
    public async Task Fecha_pasada_u_hora_fuera_del_horario_no_crean_solicitud(string fecha, string hora)
    {
        var e = await Crear(new ChatFalso(_ => Texto("ok")), "hola");

        var resultado = await e.Tools.CrearSolicitud(e.Club, e.Contacto, fecha, hora, 4, null, CancellationToken.None);

        Assert.StartsWith("No se creó", resultado);
        Assert.Empty(await SolicitudesDe(e.Contacto.Id));
        Assert.Empty(e.Alertas.Enviadas);
    }

    [Theory]
    [InlineData("2026-12-17", "08:00")]  // justo a la apertura
    [InlineData("2026-12-17", "22:30")]  // último turno antes de medianoche
    [InlineData("2026-12-19", "21:30")]  // sábado, último turno hasta 23:00
    public async Task Horarios_validos_en_los_bordes_crean_la_solicitud(string fecha, string hora)
    {
        var e = await Crear(new ChatFalso(_ => Texto("ok")), "hola");

        var resultado = await e.Tools.CrearSolicitud(e.Club, e.Contacto, fecha, hora, 2, null, CancellationToken.None);

        Assert.Contains("pendiente", resultado);
        Assert.Single(await SolicitudesDe(e.Contacto.Id));
    }
}
