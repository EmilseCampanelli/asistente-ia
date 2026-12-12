using System.Text;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo.Alertas;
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
    DerivadorAHumano derivador,
    IServiceProvider servicios,
    IEnumerable<IVerticalIA> verticales,
    IOptions<OpcionesIA> opciones,
    TimeProvider reloj,
    ILogger<ConversadorIA> log) : IConversadorIA
{
    public const int MaxRondasTools = 5;
    public const int MaxMensajesHistorial = 20;
    private const string ResumenPorTope = "La IA no pudo resolver la conversación.";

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
        // Tool común: derivar_a_humano. Si la IA deriva, el cliente ya recibió el aviso y se corta el ciclo.
        var derivado = false;
        List<AIFunction> tools = [.. (vertical?.Tools(negocio, contacto) ?? []).Where(t => t.Name != DerivadorAHumano.NombreTool)];
        tools.Add(derivador.CrearTool(negocio, contacto, () => derivado = true));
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
            if (derivado) return;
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

    private Task Derivar(Negocio negocio, Contacto contacto, CancellationToken ct) =>
        derivador.Derivar(negocio, contacto, ResumenPorTope, ct);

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

        var historial = new List<ChatMessage>();
        foreach (var m in recientes)
        {
            var rol = m.Rol == "cliente" ? ChatRole.User : ChatRole.Assistant;
            var imagen = m.Id == actual.Id && m.Tipo == "imagen" ? await DescargarImagen(m, ct) : null;
            // Solo la foto del mensaje que se está respondiendo viaja a la IA; las anteriores quedan como texto.
            historial.Add(imagen is null
                ? new ChatMessage(rol, Describir(m))
                : new ChatMessage(rol, [new TextContent(Describir(m)), imagen]));
        }
        return historial;
    }

    private const int MaxBytesImagen = 5 * 1024 * 1024;
    private static readonly string[] MimesImagen = ["image/jpeg", "image/png", "image/webp", "image/gif"];

    /// <summary>
    /// Baja la foto del cliente para pasársela a la IA. Si no se puede (media vencida, tipo no soportado, muy grande,
    /// modo simulado), devuelve <c>null</c> y la IA solo ve el aviso de que mandó una imagen. Los logs no llevan el contenido.
    /// </summary>
    private async Task<DataContent?> DescargarImagen(Mensaje m, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(m.Contenido);
            if (!doc.RootElement.TryGetProperty("media_id", out var id) || id.GetString() is not { Length: > 0 } mediaId) return null;
            var media = await whatsApp.DescargarMedia(mediaId, ct);
            var mime = media.TipoMime.Split(';')[0].Trim().ToLowerInvariant();
            if (media.Contenido.Length == 0 || media.Contenido.Length > MaxBytesImagen || !MimesImagen.Contains(mime)) return null;
            return new DataContent(media.Contenido, mime);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("No se pudo bajar la imagen de un mensaje del negocio {NegocioId}: {Error}", m.NegocioId, ex.GetType().Name);
            return null;
        }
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
