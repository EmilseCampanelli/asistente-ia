using System.Text;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Asistente.Api.Nucleo.IA;

/// <summary>
/// Conversa con el cliente: arma el prompt (reglas base + vertical + info del negocio + fecha), carga el historial,
/// llama al <see cref="IChatClient"/> con tope de rondas de tools, registra el uso en <c>uso_ia</c> y responde por WhatsApp.
/// </summary>
public class ConversadorIA(
    AppDbContext db,
    ClienteWhatsApp whatsApp,
    IAlertasStaff alertas,
    IServiceProvider servicios,
    IEnumerable<IVerticalIA> verticales,
    IOptions<OpcionesIA> opciones,
    IConfiguration config,
    TimeProvider reloj,
    ILogger<ConversadorIA> log) : IConversadorIA
{
    public const int MaxRondasTools = 5;
    public const int MaxMensajesHistorial = 20;
    private static readonly TimeSpan PausaDerivacion = TimeSpan.FromHours(12);
    public const string TextoDerivacion = "Prefiero que te ayude una persona del equipo con esto. Ya les avisé y te escriben en cuanto puedan.";

    private readonly OpcionesIA _opc = opciones.Value;

    public async Task Responder(Negocio negocio, Contacto contacto, Mensaje mensaje, CancellationToken ct)
    {
        // El cliente se resuelve acá y no en el constructor: sin IA:ApiKey la app arranca y el resto
        // del router (staff, BAJA/ALTA, botones) sigue andando; solo falla al conversar.
        IChatClient chat;
        try { chat = servicios.GetRequiredService<IChatClient>(); }
        catch (IAConfiguracionException ex)
        {
            log.LogError("IA sin configurar: {Motivo}", ex.Message);
            throw;
        }

        var vertical = verticales.FirstOrDefault(v => v.TipoNegocio == negocio.Tipo);
        var tools = vertical?.Tools(negocio, contacto) ?? [];
        var opcionesChat = new ChatOptions { Tools = [.. tools], MaxOutputTokens = _opc.MaxTokensSalida };

        var conversacion = new List<ChatMessage> { new(ChatRole.System, ArmarPrompt(negocio, vertical)) };
        conversacion.AddRange(await CargarHistorial(negocio, mensaje, ct));

        for (var ronda = 0; ; ronda++)
        {
            var respuesta = await LlamarConReintento(chat, conversacion, opcionesChat, negocio, ct);
            var llamadas = respuesta.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();

            if (llamadas.Count == 0)
            {
                var texto = respuesta.Text?.Trim();
                if (string.IsNullOrEmpty(texto)) { await Derivar(negocio, contacto, ct); return; }
                await whatsApp.EnviarTexto(negocio, mensaje.Telefono, texto, ct: ct);
                return;
            }

            // Tope: si después de 5 rondas de tools sigue pidiendo más, se deriva a una persona.
            if (ronda >= MaxRondasTools) { await Derivar(negocio, contacto, ct); return; }

            conversacion.AddRange(respuesta.Messages);
            foreach (var llamada in llamadas)
            {
                var resultado = await EjecutarTool(tools, llamada, ct);
                conversacion.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(llamada.CallId, resultado)]));
            }
        }
    }

    private async Task<ChatResponse> LlamarConReintento(IChatClient chat, List<ChatMessage> conversacion, ChatOptions opcionesChat,
        Negocio negocio, CancellationToken ct)
    {
        for (var intento = 1; ; intento++)
        {
            try
            {
                var respuesta = await chat.GetResponseAsync(conversacion, opcionesChat, ct);
                await RegistrarUso(negocio, respuesta, ct);
                return respuesta;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && intento == 1)
            {
                // Un reintento ante error del proveedor. El log solo lleva el tipo de error.
                log.LogWarning("Error del proveedor de IA ({Error}); reintentando una vez", ex.GetType().Name);
            }
        }
    }

    private async Task RegistrarUso(Negocio negocio, ChatResponse respuesta, CancellationToken ct)
    {
        db.UsoIa.Add(new UsoIa
        {
            NegocioId = negocio.Id,
            Proveedor = _opc.Proveedor.Trim().ToLowerInvariant(),
            Modelo = respuesta.ModelId ?? _opc.Modelo,
            TokensEntrada = (int)(respuesta.Usage?.InputTokenCount ?? 0),
            TokensSalida = (int)(respuesta.Usage?.OutputTokenCount ?? 0),
            CreadoEn = reloj.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync(ct);
    }

    private async Task<object?> EjecutarTool(IReadOnlyList<AIFunction> tools, FunctionCallContent llamada, CancellationToken ct)
    {
        var tool = tools.FirstOrDefault(t => t.Name == llamada.Name);
        if (tool is null) return "Error: herramienta desconocida.";
        try
        {
            return await tool.InvokeAsync(llamada.Arguments is null ? null : new AIFunctionArguments(llamada.Arguments), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("Falló la herramienta {Tool}: {Error}", llamada.Name, ex.GetType().Name);
            return "Error: la herramienta no pudo ejecutarse.";
        }
    }

    private async Task Derivar(Negocio negocio, Contacto contacto, CancellationToken ct)
    {
        // Provisorio hasta N-09, que extrae derivar_a_humano a un servicio común.
        var ahora = reloj.GetUtcNow().UtcDateTime;
        contacto.PausadoHasta = ahora + PausaDerivacion;
        contacto.UltimaAlertaEn = ahora;
        await db.SaveChangesAsync(ct);
        await alertas.AlertarStaff(negocio, "La IA no pudo resolver una conversación. Revisala en el panel.",
            config["Panel:Url"] ?? "http://localhost:5173", ct);
        await whatsApp.EnviarTexto(negocio, contacto.Telefono, TextoDerivacion, ct: ct);
    }

    private string ArmarPrompt(Negocio negocio, IVerticalIA? vertical)
    {
        var sb = new StringBuilder(PromptBase.Reglas);
        if (!string.IsNullOrWhiteSpace(vertical?.Prompt)) sb.AppendLine().AppendLine().AppendLine(vertical!.Prompt);
        sb.AppendLine().AppendLine($"Negocio: {negocio.Nombre}");
        sb.AppendLine("Información del negocio (única fuente de verdad):").AppendLine(negocio.Info);
        sb.AppendLine().Append("Fecha y hora actuales: ").Append(AhoraEnZona(negocio).ToString("dddd dd/MM/yyyy HH:mm", new System.Globalization.CultureInfo("es-AR")));
        sb.Append(" (").Append(negocio.ZonaHoraria).Append(')');
        return sb.ToString();
    }

    private DateTime AhoraEnZona(Negocio negocio)
    {
        var utc = reloj.GetUtcNow();
        try { return TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.FindSystemTimeZoneById(negocio.ZonaHoraria)).DateTime; }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return utc.UtcDateTime; }
    }

    private async Task<List<ChatMessage>> CargarHistorial(Negocio negocio, Mensaje actual, CancellationToken ct)
    {
        var desde = reloj.GetUtcNow().UtcDateTime.AddHours(-24);
        var recientes = await db.Mensajes.AsNoTracking()
            .Where(m => m.NegocioId == negocio.Id && m.Telefono == actual.Telefono && m.CreadoEn >= desde
                        && (m.Rol == "cliente" || m.Rol == "bot" || m.Rol == "persona"))
            .OrderByDescending(m => m.CreadoEn)
            .Take(MaxMensajesHistorial)
            .ToListAsync(ct);
        recientes.Reverse();
        if (recientes.All(m => m.Id != actual.Id)) recientes.Add(actual);

        return recientes
            .Select(m => new ChatMessage(m.Rol == "cliente" ? ChatRole.User : ChatRole.Assistant, Describir(m)))
            .ToList();
    }

    /// <summary>Texto que ve la IA de un mensaje guardado. Las imágenes y otros tipos se indican, no se interpretan.</summary>
    private static string Describir(Mensaje m)
    {
        string? Campo(string nombre)
        {
            try
            {
                using var doc = JsonDocument.Parse(m.Contenido);
                return doc.RootElement.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            }
            catch (JsonException) { return null; }
        }

        return m.Tipo switch
        {
            "texto" => Campo("texto") ?? "",
            "boton" => Campo("titulo") ?? Campo("id") ?? "[botón]",
            "imagen" => $"[El cliente envió una imagen] {Campo("texto")}".Trim(),
            "plantilla" => "[Se envió un aviso automático]",
            _ => "[Mensaje de un tipo no soportado]"
        };
    }
}
