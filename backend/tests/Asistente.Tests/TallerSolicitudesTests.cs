using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Alertas;
using Asistente.Api.Nucleo.IA;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Taller;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asistente.Tests;

/// <summary>
/// T-06: tool <c>crear_solicitud_turno</c> del taller, con IChatClient falso. Hoy (reloj fijo) es miércoles 16/12/2026 12:00 (Argentina).
/// El taller abre lun-vie 08:00-18:00 y sáb 08:00-13:00; el domingo está cerrado.
/// </summary>
[Collection("postgres")]
public class TallerSolicitudesTests(PostgresFixture postgres) : IAsyncLifetime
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

    private class AlertasEspia : IAlertasStaff
    {
        public List<(string Texto, string Link)> Enviadas { get; } = [];
        public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct)
        {
            Enviadas.Add((texto, linkPanel));
            return Task.CompletedTask;
        }
    }

    private static readonly RelojFijo Reloj = new(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));
    private readonly List<string> _telefonos = [];
    private readonly List<Guid> _contactos = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var db = postgres.CrearContexto();
        await db.Solicitudes.Where(s => _contactos.Contains(s.ContactoId)).ExecuteDeleteAsync();
        await db.Diagnosticos.Where(d => _contactos.Contains(d.ContactoId)).ExecuteDeleteAsync();
        await db.Mensajes.Where(m => _telefonos.Contains(m.Telefono)).ExecuteDeleteAsync();
    }

    private static ChatResponse Texto(string t) => new(new ChatMessage(ChatRole.Assistant, t));

    private static ChatResponse Llama(string tool, Dictionary<string, object?> args) =>
        new(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent(Guid.NewGuid().ToString("N"), tool, args)]));

    private static ChatResponse PideTurno(string fecha, string? hora, string motivo, string? patente = null) =>
        Llama(ToolsTaller.NombreCrearSolicitud, new() { ["fecha"] = fecha, ["hora"] = hora, ["motivo"] = motivo, ["patente"] = patente });

    private static string ResultadoTool(IList<ChatMessage> msgs) =>
        msgs.SelectMany(m => m.Contents).OfType<FunctionResultContent>().Last().Result?.ToString() ?? "";

    private async Task<(Negocio Taller, Contacto Contacto, Mensaje Mensaje)> Cargar(int cliente, string texto)
    {
        await using var db = postgres.CrearContexto();
        var taller = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == AppDbContext.TallerId);
        var contacto = await db.Contactos.AsNoTracking().SingleAsync(c => c.Id == DatosPruebaTaller.IdCliente(cliente));
        var mensaje = new Mensaje
        {
            NegocioId = taller.Id, Telefono = contacto.Telefono, Rol = "cliente", WaMessageId = $"wamid.{Guid.NewGuid():N}", Tipo = "texto",
            Contenido = JsonSerializer.Serialize(new { texto }), CreadoEn = Reloj.GetUtcNow().UtcDateTime.AddMinutes(-1)
        };
        db.Mensajes.Add(mensaje);
        await db.SaveChangesAsync();
        _telefonos.Add(contacto.Telefono);
        _contactos.Add(contacto.Id);
        return (taller, contacto, mensaje);
    }

    private (ConversadorIA Ia, ToolsTaller Tools, AlertasEspia Alertas) Armar(IChatClient chat)
    {
        var db = postgres.CrearContexto();
        var http = new HttpClient(new MensajesOk()) { BaseAddress = new Uri("https://graph.test/") };
        var wa = new ClienteWhatsApp(db, http, Options.Create(new OpcionesWhatsApp { Modo = "real", Token = "token-de-prueba" }), Reloj, NullLogger<ClienteWhatsApp>.Instance);
        var servicios = new ServiceCollection().AddSingleton(chat).BuildServiceProvider();
        var config = new ConfigurationBuilder().Build();
        var alertas = new AlertasEspia();
        var derivador = new DerivadorAHumano(db, wa, alertas, config, Reloj);
        var tools = new ToolsTaller(db, alertas, config, Reloj);
        var ia = new ConversadorIA(db, wa, derivador, servicios, [new VerticalTaller(tools)],
            Options.Create(new OpcionesIA { Proveedor = "anthropic", Modelo = "modelo-configurado" }), Reloj, NullLogger<ConversadorIA>.Instance);
        return (ia, tools, alertas);
    }

    private class MensajesOk : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"messages\":[{{\"id\":\"wamid.{Guid.NewGuid():N}\"}}]}}")
            });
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
        return mensajes.Select(m => JsonDocument.Parse(m.Contenido).RootElement.GetProperty("texto").GetString() ?? "").ToList();
    }

    [Fact]
    public void El_prompt_pide_juntar_datos_confirmar_y_nunca_decir_reservado()
    {
        var p = PromptTaller.Texto;

        Assert.Contains("crear_solicitud_turno", p);
        Assert.Contains("día, hora y motivo", p);
        Assert.Contains("pedí que lo confirme", p);
        Assert.Contains("Solo cuando el cliente confirme", p);
        Assert.Contains("Nunca digas que el turno está reservado ni confirmado", p);
        Assert.Contains("el taller lo confirma después", p);
    }

    [Fact]
    public async Task La_vertical_expone_crear_solicitud_turno_sin_contacto_ni_negocio()
    {
        var (taller, contacto, _) = await Cargar(1, "hola");
        var vertical = new VerticalTaller(Armar(new ChatFalso(_ => Texto("ok"))).Tools);

        var tool = vertical.Tools(taller, contacto).Single(t => t.Name == "crear_solicitud_turno");

        Assert.Equal(["fecha", "hora", "motivo", "patente"],
            tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToList());
    }

    // Un diagnóstico termina en un pedido de turno que el staff ve (pendiente, en /solicitudes y por alerta).
    [Fact]
    public async Task Un_diagnostico_termina_en_un_pedido_pendiente_con_alerta_al_staff_y_sin_decir_reservado()
    {
        var chat = new ChatFalso(
            _ => Llama(ToolsTaller.NombreGuardarDiagnostico, new()
            {
                ["sintomas"] = "Ruido al arrancar en frío", ["causas_posibles"] = new[] { "Correa floja" }, ["urgencia"] = "media",
                ["resumen"] = "Ruido en frío", ["patente"] = null
            }),
            _ => Texto("Podría ser la correa. ¿Querés un turno?"));
        var (taller, contacto, mensaje) = await Cargar(3, "Hace ruido al arrancar");
        var (ia, _, alertas) = Armar(chat);
        await ia.Responder(taller, contacto, mensaje, CancellationToken.None);

        var chat2 = new ChatFalso(
            _ => PideTurno("2026-12-17", "09:30", "diagnostico", "abc 125"),
            msgs => Texto(ResultadoTool(msgs).Contains(ToolsTaller.TextoAlCliente) ? ToolsTaller.TextoAlCliente : "Error"));
        var (ia2, _, alertas2) = Armar(chat2);
        var (_, _, mensaje2) = await Cargar(3, "Dale, el jueves a las 9:30");
        await ia2.Responder(taller, contacto, mensaje2, CancellationToken.None);

        var s = Assert.Single(await SolicitudesDe(contacto.Id));
        Assert.Equal("pendiente", s.Estado);
        Assert.Equal(new DateOnly(2026, 12, 17), s.Fecha);
        Assert.Equal(new TimeOnly(9, 30), s.Hora);
        var detalle = JsonDocument.Parse(s.Detalle).RootElement;
        Assert.Equal("diagnostico", detalle.GetProperty("motivo").GetString());
        Assert.NotEqual(Guid.Empty, detalle.GetProperty("vehiculo_id").GetGuid());   // ABC125 es de este cliente
        var alerta = Assert.Single(alertas2.Enviadas);
        Assert.Contains($"#{s.Numero}", alerta.Texto);
        Assert.EndsWith("/solicitudes", alerta.Link);
        Assert.DoesNotContain("Cliente 03", alerta.Texto);
        Assert.DoesNotContain(contacto.Telefono, alerta.Texto);
        var respuestas = await TextosBot(contacto.Telefono);
        Assert.Contains(ToolsTaller.TextoAlCliente, respuestas.Last());
        Assert.DoesNotContain("reservad", respuestas.Last(), StringComparison.OrdinalIgnoreCase);
        Assert.Single(alertas.Enviadas);   // la del diagnóstico
    }

    [Theory]
    [InlineData("2026-12-15", "10:00")]   // ayer
    [InlineData("2026-12-16", "11:00")]   // hoy, hora que ya pasó
    [InlineData("2026-12-16", "12:00")]   // justo ahora
    public async Task Fecha_pasada_no_crea_solicitud(string fecha, string hora)
    {
        var (taller, contacto, _) = await Cargar(4, "hola");
        var (_, tools, alertas) = Armar(new ChatFalso(_ => Texto("ok")));

        var r = await tools.CrearSolicitud(taller, contacto, fecha, hora, "service", null, CancellationToken.None);

        Assert.Contains("ya pasaron", r);
        Assert.Empty(await SolicitudesDe(contacto.Id));
        Assert.Empty(alertas.Enviadas);
    }

    [Theory]
    [InlineData("2026-12-17", "18:00")]   // jueves, a la hora de cierre
    [InlineData("2026-12-17", "07:30")]   // jueves, antes de abrir
    [InlineData("2026-12-19", "14:00")]   // sábado, el taller cierra a las 13
    [InlineData("2026-12-20", "10:00")]   // domingo, cerrado
    [InlineData("2026-12-20", null)]      // domingo sin hora: también cerrado
    public async Task Fuera_del_horario_del_taller_no_crea_solicitud_y_dice_el_horario(string fecha, string? hora)
    {
        var (taller, contacto, _) = await Cargar(4, "hola");
        var (_, tools, alertas) = Armar(new ChatFalso(_ => Texto("ok")));

        var r = await tools.CrearSolicitud(taller, contacto, fecha, hora, "service", null, CancellationToken.None);

        Assert.Contains("cerrado", r);
        Assert.Empty(await SolicitudesDe(contacto.Id));
        Assert.Empty(alertas.Enviadas);
    }

    [Fact]
    public async Task Sin_hora_alcanza_con_que_el_taller_abra_ese_dia_y_el_sabado_a_la_manana_es_valido()
    {
        var (taller, contacto, _) = await Cargar(5, "hola");
        var (_, tools, _) = Armar(new ChatFalso(_ => Texto("ok")));

        await tools.CrearSolicitud(taller, contacto, "2026-12-17", null, "service", null, CancellationToken.None);
        await tools.CrearSolicitud(taller, contacto, "2026-12-19", "12:30", "service", null, CancellationToken.None);

        var solicitudes = await SolicitudesDe(contacto.Id);
        Assert.Equal(2, solicitudes.Count);
        Assert.Contains(solicitudes, s => s.Hora is null);
    }

    [Theory]
    [InlineData("mañana", "10:00", "service", "La fecha no es válida")]
    [InlineData("2026-12-17", "a la tarde", "service", "La hora no es válida")]
    [InlineData("2026-12-17", "10:00", "chapa", "el motivo tiene que ser")]
    [InlineData("2026-12-17", "10:00", null, "el motivo tiene que ser")]
    public async Task Datos_invalidos_devuelven_error_y_no_crean_nada(string fecha, string hora, string? motivo, string esperado)
    {
        var (taller, contacto, _) = await Cargar(4, "hola");
        var (_, tools, alertas) = Armar(new ChatFalso(_ => Texto("ok")));

        var r = await tools.CrearSolicitud(taller, contacto, fecha, hora, motivo, null, CancellationToken.None);

        Assert.Contains(esperado, r, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await SolicitudesDe(contacto.Id));
        Assert.Empty(alertas.Enviadas);
    }

    [Fact]
    public async Task Una_patente_de_otro_cliente_no_se_asocia()
    {
        var (taller, contacto, _) = await Cargar(4, "hola");
        var (_, tools, _) = Armar(new ChatFalso(_ => Texto("ok")));

        var r = await tools.CrearSolicitud(taller, contacto, "2026-12-17", "10:00", "service", "ABC125", CancellationToken.None);   // ABC125 es del cliente 3

        var s = Assert.Single(await SolicitudesDe(contacto.Id));
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(s.Detalle).RootElement.GetProperty("vehiculo_id").ValueKind);
        Assert.Contains("no figura a su nombre", r);
    }
}
