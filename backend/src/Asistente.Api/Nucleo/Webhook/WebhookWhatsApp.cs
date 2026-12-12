using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asistente.Api.Nucleo.Webhook;

public static class WebhookWhatsApp
{
    public static void MapWebhookWhatsApp(this IEndpointRouteBuilder app)
    {
        app.MapGet("/webhooks/whatsapp", Verificar);
        app.MapPost("/webhooks/whatsapp", Recibir);
    }

    // Verificación de Meta: devuelve hub.challenge si el token coincide.
    private static IResult Verificar(HttpRequest pedido, IOptions<OpcionesWhatsApp> opciones)
    {
        var token = opciones.Value.VerifyToken;
        var q = pedido.Query;
        if (q["hub.mode"] == "subscribe" && !string.IsNullOrEmpty(token) && q["hub.verify_token"] == token)
            return Results.Text(q["hub.challenge"].ToString(), "text/plain");
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> Recibir(
        HttpRequest pedido,
        AppDbContext db,
        ColaMensajes cola,
        IOptions<OpcionesWhatsApp> opciones,
        TimeProvider reloj,
        ILogger<ColaMensajes> log,
        CancellationToken ct)
    {
        using var ms = new MemoryStream();
        await pedido.Body.CopyToAsync(ms, ct);
        var cuerpo = ms.ToArray();

        if (!FirmaWhatsApp.Verificar(cuerpo, pedido.Headers["X-Hub-Signature-256"], opciones.Value.AppSecret))
        {
            log.LogWarning("Webhook de WhatsApp con firma inválida");
            return Results.Unauthorized();
        }

        JsonDocument doc;
        try { doc = JsonDocument.Parse(cuerpo); }
        catch (JsonException)
        {
            log.LogWarning("Webhook de WhatsApp con cuerpo que no es JSON");
            return Results.Ok();
        }

        using (doc)
        {
            foreach (var valor in Valores(doc.RootElement))
            {
                // Los eventos de estado (entregado, leído) no traen "messages": se ignoran.
                if (!valor.TryGetProperty("messages", out var mensajes) || mensajes.ValueKind != JsonValueKind.Array) continue;

                var phoneNumberId = valor.TryGetProperty("metadata", out var meta) ? Texto(meta, "phone_number_id") : null;
                var negocio = string.IsNullOrEmpty(phoneNumberId)
                    ? null
                    : await db.Negocios.AsNoTracking().FirstOrDefaultAsync(n => n.WaPhoneNumberId == phoneNumberId, ct);
                if (negocio is not { Activo: true })
                {
                    log.LogWarning("Webhook de WhatsApp para un negocio inexistente o inactivo");
                    continue;
                }

                foreach (var m in mensajes.EnumerateArray())
                {
                    var waId = Texto(m, "id");
                    var telefono = Texto(m, "from");
                    if (waId is null || telefono is null) continue;

                    var (tipo, contenido) = Convertir(m);
                    var id = Guid.NewGuid();
                    var insertadas = await db.Database.ExecuteSqlInterpolatedAsync($"""
                        insert into mensajes (id, negocio_id, telefono, rol, wa_message_id, tipo, contenido, creado_en)
                        values ({id}, {negocio.Id}, {telefono}, 'cliente', {waId}, {tipo}, {contenido}::jsonb, {reloj.GetUtcNow().UtcDateTime})
                        on conflict (wa_message_id) do nothing
                        """, ct);

                    if (insertadas == 0)
                    {
                        log.LogInformation("Mensaje duplicado ignorado (negocio {NegocioId})", negocio.Id);
                        continue;
                    }
                    cola.Encolar(id);
                }
            }
        }

        return Results.Ok();
    }

    private static IEnumerable<JsonElement> Valores(JsonElement raiz)
    {
        if (!raiz.TryGetProperty("entry", out var entradas) || entradas.ValueKind != JsonValueKind.Array) yield break;
        foreach (var entrada in entradas.EnumerateArray())
        {
            if (!entrada.TryGetProperty("changes", out var cambios) || cambios.ValueKind != JsonValueKind.Array) continue;
            foreach (var cambio in cambios.EnumerateArray())
                if (cambio.TryGetProperty("value", out var valor)) yield return valor;
        }
    }

    // Tipos del plan: texto, imagen, boton. Lo demás (audio, etc.) se guarda como "otro" sin contenido.
    private static (string Tipo, string Contenido) Convertir(JsonElement m)
    {
        var tipo = Texto(m, "type");
        switch (tipo)
        {
            case "text" when m.TryGetProperty("text", out var t):
                return ("texto", JsonSerializer.Serialize(new { texto = Texto(t, "body") }));
            case "image" when m.TryGetProperty("image", out var i):
                return ("imagen", JsonSerializer.Serialize(new { media_id = Texto(i, "id"), mime = Texto(i, "mime_type"), texto = Texto(i, "caption") }));
            case "interactive" when m.TryGetProperty("interactive", out var inter)
                                    && inter.TryGetProperty("button_reply", out var b):
                return ("boton", JsonSerializer.Serialize(new { id = Texto(b, "id"), titulo = Texto(b, "title") }));
            case "button" when m.TryGetProperty("button", out var bp):
                return ("boton", JsonSerializer.Serialize(new { id = Texto(bp, "payload"), titulo = Texto(bp, "text") }));
            default:
                return ("otro", JsonSerializer.Serialize(new { tipo_original = tipo }));
        }
    }

    private static string? Texto(JsonElement e, string propiedad) =>
        e.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
