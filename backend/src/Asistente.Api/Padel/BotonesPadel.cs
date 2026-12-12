using System.Globalization;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Padel;

/// <summary>
/// Botón "Lo quiero" (payload <c>tomar:&lt;turno_id&gt;</c>). Sin IA: el primero que llega se queda el turno,
/// y eso lo decide un único UPDATE condicional en la base, no el código de la aplicación.
/// </summary>
public class BotonesPadel(
    AppDbContext db,
    ClienteWhatsApp whatsApp,
    IAlertasStaff alertas,
    IConfiguration config,
    TimeProvider reloj,
    ILogger<BotonesPadel> log) : IManejadorBotones
{
    public const string TextoTomado = "¡Es tuyo! El club te confirma en un rato.";
    public const string TextoOcupado = "Uh, ya se ocupó. Te avisamos en la próxima.";
    public const string TextoNoDisponible = "Ese turno ya no está disponible. Te avisamos en la próxima.";

    private static readonly CultureInfo Es = new("es-AR");

    public string TipoNegocio => "padel";

    public async Task<bool> Manejar(Negocio negocio, Contacto contacto, string botonId, CancellationToken ct)
    {
        if (!botonId.StartsWith(TurnosLiberados.PrefijoBotonTomar, StringComparison.Ordinal)) return false;
        if (!Guid.TryParse(botonId.AsSpan(TurnosLiberados.PrefijoBotonTomar.Length), out var turnoId)) return false;

        var ahora = reloj.GetUtcNow().UtcDateTime;

        // El primero gana: solo uno de los UPDATE simultáneos encuentra la fila en estado 'ofrecido'.
        // Tiene que existir la oferta para este jugador y el ofrecimiento no puede haber vencido.
        var filas = await db.TurnosLiberados
            .Where(t => t.Id == turnoId && t.NegocioId == negocio.Id && t.Estado == "ofrecido" && t.VenceEn > ahora
                && db.Ofertas.Any(o => o.TurnoLiberadoId == t.Id && o.ContactoId == contacto.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Estado, "tomado").SetProperty(t => t.TomadoPor, contacto.Id), ct);

        var turno = await db.TurnosLiberados.AsNoTracking().SingleOrDefaultAsync(t => t.Id == turnoId && t.NegocioId == negocio.Id, ct);

        if (filas == 1 && turno is not null)
        {
            log.LogInformation("Turno liberado {Numero} del negocio {NegocioId}: tomado", turno.Numero, negocio.Id);
            await whatsApp.EnviarTexto(negocio, contacto.Telefono, TextoTomado, ct: ct);
            await AlertarTomado(negocio, contacto, turno, ct);
            return true;
        }

        // No lo tomó. Si ya era suyo (tocó dos veces) se le repite la confirmación, sin alertar de nuevo.
        var texto = turno switch
        {
            { Estado: "tomado" } t when t.TomadoPor == contacto.Id => TextoTomado,
            { Estado: "tomado" } => TextoOcupado,
            _ => TextoNoDisponible
        };
        await whatsApp.EnviarTexto(negocio, contacto.Telefono, texto, ct: ct);
        return true;
    }

    private async Task AlertarTomado(Negocio negocio, Contacto contacto, TurnoLiberado turno, CancellationToken ct)
    {
        var quien = string.IsNullOrWhiteSpace(contacto.Nombre) ? "Un jugador" : contacto.Nombre.Trim();
        var texto = $"{quien} tomó la {turno.Cancha} del {turno.Fecha.ToString("dddd dd/MM", Es)} {turno.Hora:HH:mm}. Cargalo en tu sistema.";
        try
        {
            await alertas.AlertarStaff(negocio, texto, $"{config["Panel:Url"] ?? "http://localhost:5173"}/turnos-liberados", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // El turno ya es del jugador y está guardado; el staff lo ve igual en el panel.
            log.LogWarning("No se pudo alertar al staff del turno {Numero}: {Error}", turno.Numero, ex.GetType().Name);
        }
    }
}
