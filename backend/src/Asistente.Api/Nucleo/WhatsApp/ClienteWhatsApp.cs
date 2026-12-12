using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Asistente.Api.Datos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asistente.Api.Nucleo.WhatsApp;

public class OpcionesWhatsApp
{
    public const string Seccion = "WhatsApp";

    public string Modo { get; set; } = "simulado";          // real | simulado
    public string Token { get; set; } = "";
    public string AppSecret { get; set; } = "";
    public string VerifyToken { get; set; } = "";
    public string VersionApi { get; set; } = "v21.0";
    public bool EsSimulado => !string.Equals(Modo, "real", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Se intentó mandar texto libre o botones fuera de la ventana de 24 h; solo se puede una plantilla.</summary>
public class VentanaCerradaException() : InvalidOperationException("Fuera de la ventana de 24 h solo se puede enviar una plantilla.");

public record BotonRespuesta(string Id, string Titulo);
public record MediaDescargada(byte[] Contenido, string TipoMime);

/// <summary>
/// Envía y recibe por WhatsApp Cloud API. En modo simulado no llama a Meta: escribe el envío
/// en el log (sin el contenido) y lo guarda en <c>mensajes</c> igual.
/// Reglas (N-10): texto y botones solo dentro de la ventana de 24 h; plantillas solo a quien aceptó avisos.
/// </summary>
public class ClienteWhatsApp(
    AppDbContext db,
    HttpClient http,
    IOptions<OpcionesWhatsApp> opciones,
    TimeProvider reloj,
    ILogger<ClienteWhatsApp> log)
{
    private readonly OpcionesWhatsApp _opc = opciones.Value;

    /// <summary>Texto libre. Solo dentro de la ventana de 24 h; si no, lanza <see cref="VentanaCerradaException"/>.</summary>
    public async Task<string> EnviarTexto(Negocio negocio, string telefono, string texto, string rol = "bot", CancellationToken ct = default)
    {
        await ExigirVentana(negocio, telefono, ct);
        return await Enviar(negocio, telefono, rol, "texto",
            new { messaging_product = "whatsapp", to = telefono, type = "text", text = new { body = texto } },
            new { texto }, ct);
    }

    /// <summary>
    /// Plantilla. Es el único envío permitido fuera de la ventana de 24 h. A un contacto dado de baja o que no aceptó
    /// avisos no se le envía: devuelve <c>null</c> y no guarda nada. La regla no se aplica a teléfonos del staff
    /// (alertas internas). Devuelve el id del mensaje, o <c>null</c> si no se envió.
    /// </summary>
    public async Task<string?> EnviarPlantilla(Negocio negocio, string telefono, string plantilla, IReadOnlyList<string>? parametros = null,
        string idioma = "es_AR", string? payloadBoton = null, IReadOnlyList<string>? payloadsBotones = null, CancellationToken ct = default)
    {
        if (!await PuedeRecibirPlantilla(negocio, telefono, ct))
        {
            log.LogInformation("Plantilla no enviada por falta de consentimiento: negocio {NegocioId}", negocio.Id);
            return null;
        }

        var componentes = new List<object>();
        if (parametros is { Count: > 0 })
            componentes.Add(new { type = "body", parameters = parametros.Select(p => new { type = "text", text = p }).ToArray() });
        // Botones de respuesta rápida: el payload vuelve cuando el cliente lo toca (por ejemplo "tomar:<id>").
        // payloadBoton es el botón único (pádel); payloadsBotones lleva uno por botón, en orden (taller: "Quiero turno" y "Ya lo hice").
        var payloads = payloadsBotones ?? (payloadBoton is null ? [] : new[] { payloadBoton });
        for (var i = 0; i < payloads.Count; i++)
            componentes.Add(new { type = "button", sub_type = "quick_reply", index = i.ToString(), parameters = new[] { new { type = "payload", payload = payloads[i] } } });
        return await Enviar(negocio, telefono, "bot", "plantilla",
            new
            {
                messaging_product = "whatsapp", to = telefono, type = "template",
                template = new { name = plantilla, language = new { code = idioma }, components = componentes }
            },
            new { plantilla, parametros = parametros ?? [], boton = payloads.Count > 0, botones = payloads.Count }, ct);
    }

    /// <summary>Mensaje con botones. Solo dentro de la ventana de 24 h; si no, lanza <see cref="VentanaCerradaException"/>.</summary>
    public async Task<string> EnviarBotones(Negocio negocio, string telefono, string texto, IReadOnlyList<BotonRespuesta> botones,
        CancellationToken ct = default)
    {
        await ExigirVentana(negocio, telefono, ct);
        return await Enviar(negocio, telefono, "bot", "texto",
            new
            {
                messaging_product = "whatsapp", to = telefono, type = "interactive",
                interactive = new
                {
                    type = "button",
                    body = new { text = texto },
                    action = new { buttons = botones.Select(b => new { type = "reply", reply = new { id = b.Id, title = b.Titulo } }).ToArray() }
                }
            },
            new { texto, botones }, ct);
    }

    private async Task ExigirVentana(Negocio negocio, string telefono, CancellationToken ct)
    {
        if (!await DentroDeVentana24h(negocio, telefono, ct))
            throw new VentanaCerradaException();
    }

    private async Task<bool> PuedeRecibirPlantilla(Negocio negocio, string telefono, CancellationToken ct)
    {
        if (await db.Staff.AnyAsync(s => s.NegocioId == negocio.Id && s.Telefono == telefono, ct))
            return true;
        return await db.Contactos.AnyAsync(
            c => c.NegocioId == negocio.Id && c.Telefono == telefono && c.AceptaAvisos && c.BajaEn == null, ct);
    }

    public async Task<MediaDescargada> DescargarMedia(string mediaId, CancellationToken ct = default)
    {
        if (_opc.EsSimulado)
        {
            log.LogInformation("WhatsApp simulado: descarga de media");
            return new MediaDescargada([], "application/octet-stream");
        }

        using var pedidoInfo = Pedido(HttpMethod.Get, $"{_opc.VersionApi}/{mediaId}");
        using var respInfo = await http.SendAsync(pedidoInfo, ct);
        respInfo.EnsureSuccessStatusCode();
        var info = await respInfo.Content.ReadFromJsonAsync<JsonElement>(ct);
        var url = info.GetProperty("url").GetString() ?? throw new InvalidOperationException("Meta no devolvió la URL de la media.");
        var mime = info.TryGetProperty("mime_type", out var m) ? m.GetString() ?? "" : "";

        using var pedidoArchivo = Pedido(HttpMethod.Get, url);
        using var respArchivo = await http.SendAsync(pedidoArchivo, ct);
        respArchivo.EnsureSuccessStatusCode();
        return new MediaDescargada(await respArchivo.Content.ReadAsByteArrayAsync(ct), mime);
    }

    /// <summary>True si el cliente escribió en las últimas 24 h (se puede mandar texto libre).</summary>
    public async Task<bool> DentroDeVentana24h(Negocio negocio, string telefono, CancellationToken ct = default)
    {
        var desde = reloj.GetUtcNow().UtcDateTime.AddHours(-24);
        return await db.Mensajes.AnyAsync(
            x => x.NegocioId == negocio.Id && x.Telefono == telefono && x.Rol == "cliente" && x.CreadoEn >= desde, ct);
    }

    private async Task<string> Enviar(Negocio negocio, string telefono, string rol, string tipo, object cuerpoMeta, object contenido, CancellationToken ct)
    {
        string waMessageId;
        if (_opc.EsSimulado)
        {
            waMessageId = $"sim.{Guid.NewGuid():N}";
            log.LogInformation("WhatsApp simulado: envío {Tipo} del negocio {NegocioId}", tipo, negocio.Id);
        }
        else
        {
            using var pedido = Pedido(HttpMethod.Post, $"{_opc.VersionApi}/{negocio.WaPhoneNumberId}/messages");
            pedido.Content = JsonContent.Create(cuerpoMeta);
            using var resp = await http.SendAsync(pedido, ct);
            if (!resp.IsSuccessStatusCode)
            {
                log.LogWarning("Meta rechazó un envío {Tipo} del negocio {NegocioId}: HTTP {Estado}", tipo, negocio.Id, (int)resp.StatusCode);
                resp.EnsureSuccessStatusCode();
            }
            var json = await resp.Content.ReadFromJsonAsync<JsonElement>(ct);
            waMessageId = json.GetProperty("messages")[0].GetProperty("id").GetString()
                ?? throw new InvalidOperationException("Meta no devolvió el id del mensaje.");
        }

        db.Mensajes.Add(new Mensaje
        {
            NegocioId = negocio.Id,
            Telefono = telefono,
            Rol = rol,
            WaMessageId = waMessageId,
            Tipo = tipo,
            Contenido = JsonSerializer.Serialize(contenido),
            CreadoEn = reloj.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync(ct);
        return waMessageId;
    }

    private HttpRequestMessage Pedido(HttpMethod metodo, string ruta)
    {
        var pedido = new HttpRequestMessage(metodo, ruta);
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opc.Token);
        return pedido;
    }
}
