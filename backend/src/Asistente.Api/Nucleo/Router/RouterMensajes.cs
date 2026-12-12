using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Nucleo.Router;

/// <summary>
/// Router del núcleo, en este orden: staff, upsert del contacto, BAJA/ALTA, botones, contacto pausado, IA.
/// Los primeros pasos son código determinista y no usan IA.
/// </summary>
public class RouterMensajes(
    AppDbContext db,
    ClienteWhatsApp whatsApp,
    IEnumerable<IManejadorBotones> manejadoresBotones,
    IConversadorIA conversador,
    IAlertasStaff alertas,
    IConfiguration config,
    TimeProvider reloj,
    ILogger<RouterMensajes> log) : IRouterMensajes
{
    private static readonly TimeSpan IntervaloAlertas = TimeSpan.FromMinutes(30);

    public async Task Procesar(Mensaje mensaje, Negocio negocio, IServiceProvider servicios, CancellationToken ct)
    {
        var linkPanel = config["Panel:Url"] ?? "http://localhost:5173";

        // 1. Staff: no conversa con el bot.
        if (await db.Staff.AnyAsync(s => s.NegocioId == negocio.Id && s.Telefono == mensaje.Telefono, ct))
        {
            await whatsApp.EnviarTexto(negocio, mensaje.Telefono, $"Para gestionar, entrá al panel: {linkPanel}", ct: ct);
            return;
        }

        // 2. Contacto.
        var contacto = await ObtenerOCrearContacto(negocio, mensaje.Telefono, ct);
        var ahora = reloj.GetUtcNow().UtcDateTime;

        // 3. BAJA / ALTA.
        if (mensaje.Tipo == "texto")
        {
            var texto = Campo(mensaje.Contenido, "texto")?.Trim();
            if (string.Equals(texto, "BAJA", StringComparison.OrdinalIgnoreCase))
            {
                contacto.AceptaAvisos = false;
                contacto.BajaEn = ahora;
                await db.SaveChangesAsync(ct);
                await whatsApp.EnviarTexto(negocio, mensaje.Telefono,
                    "Listo, no te enviamos más avisos. Si querés volver a recibirlos, escribí ALTA.", ct: ct);
                return;
            }
            if (string.Equals(texto, "ALTA", StringComparison.OrdinalIgnoreCase))
            {
                contacto.AceptaAvisos = true;
                contacto.AceptaAvisosEn = ahora;
                contacto.BajaEn = null;
                await db.SaveChangesAsync(ct);
                await whatsApp.EnviarTexto(negocio, mensaje.Telefono,
                    "Listo, volvés a recibir nuestros avisos. Para dejar de recibirlos, escribí BAJA.", ct: ct);
                return;
            }
        }

        // 4. Botones: los resuelve la vertical, sin IA. Si ninguna lo reconoce, sigue el flujo normal.
        if (mensaje.Tipo == "boton")
        {
            var botonId = Campo(mensaje.Contenido, "id");
            var manejador = manejadoresBotones.FirstOrDefault(m => m.TipoNegocio == negocio.Tipo);
            if (botonId is not null && manejador is not null && await manejador.Manejar(negocio, contacto, botonId, ct))
                return;
            log.LogInformation("Botón sin manejador para el negocio {NegocioId}", negocio.Id);
        }

        // 5. Pausado (derivado a una persona): el bot no conversa, se alerta al staff como máximo cada 30 minutos.
        if (contacto.PausadoHasta is { } hasta && hasta > ahora)
        {
            if (contacto.UltimaAlertaEn is null || ahora - contacto.UltimaAlertaEn >= IntervaloAlertas)
            {
                await alertas.AlertarStaff(negocio, "Un cliente derivado escribió de nuevo. Revisá la conversación en el panel.", linkPanel, ct);
                contacto.UltimaAlertaEn = ahora;
                await db.SaveChangesAsync(ct);
            }
            return;
        }

        // 6. IA.
        await conversador.Responder(negocio, contacto, mensaje, ct);
    }

    private async Task<Contacto> ObtenerOCrearContacto(Negocio negocio, string telefono, CancellationToken ct)
    {
        var contacto = await db.Contactos.FirstOrDefaultAsync(c => c.NegocioId == negocio.Id && c.Telefono == telefono, ct);
        if (contacto is not null) return contacto;

        contacto = new Contacto
        {
            NegocioId = negocio.Id,
            Telefono = telefono,
            CreadoEn = reloj.GetUtcNow().UtcDateTime
        };
        db.Contactos.Add(contacto);
        await db.SaveChangesAsync(ct);
        return contacto;
    }

    private static string? Campo(string json, string nombre)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }
        catch (JsonException) { return null; }
    }
}
