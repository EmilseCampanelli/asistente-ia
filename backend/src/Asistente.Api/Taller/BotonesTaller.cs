using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Tareas;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Taller;

/// <summary>
/// Botones de la plantilla <c>recordatorio_service</c> (spec 003, T-08). Sin IA.
/// <c>service_turno:&lt;vehiculo_id&gt;</c> pregunta el día (con el modelo y la patente en el texto, así la IA sigue la conversación
/// y usa <c>crear_solicitud_turno</c> con esa patente); <c>service_hecho:&lt;vehiculo_id&gt;</c> deja <c>ultimo_service</c> en hoy.
/// Solo actúan si el vehículo es del contacto que toca el botón y del negocio; si no, la respuesta es neutra y no se toca nada.
/// </summary>
public class BotonesTaller(AppDbContext db, ClienteWhatsApp whatsApp, TimeProvider reloj, ILogger<BotonesTaller> log) : IManejadorBotones
{
    public const string TextoNoEncontrado = "No encontramos ese vehículo. Escribinos y te ayudamos.";
    public const string TextoHecho = "¡Gracias! Anotamos tu service de hoy y te avisamos cuando toque el próximo.";

    public string TipoNegocio => "taller";

    public static string TextoTurno(string descripcion) => $"¡Dale! Para el service de tu {descripcion}, ¿qué día te queda bien?";

    public async Task<bool> Manejar(Negocio negocio, Contacto contacto, string botonId, CancellationToken ct)
    {
        bool turno;
        string resto;
        if (botonId.StartsWith(RecordatoriosService.PrefijoBotonTurno, StringComparison.Ordinal))
        {
            turno = true;
            resto = botonId[RecordatoriosService.PrefijoBotonTurno.Length..];
        }
        else if (botonId.StartsWith(RecordatoriosService.PrefijoBotonHecho, StringComparison.Ordinal))
        {
            turno = false;
            resto = botonId[RecordatoriosService.PrefijoBotonHecho.Length..];
        }
        else return false;
        if (!Guid.TryParse(resto, out var vehiculoId)) return false;

        // Privacidad: el vehículo tiene que ser de este contacto y de este negocio.
        var vehiculo = await db.Vehiculos.AsNoTracking()
            .SingleOrDefaultAsync(v => v.Id == vehiculoId && v.NegocioId == negocio.Id && v.ContactoId == contacto.Id, ct);
        if (vehiculo is null)
        {
            log.LogInformation("Botón de service sobre un vehículo que no corresponde, negocio {NegocioId}", negocio.Id);
            await whatsApp.EnviarTexto(negocio, contacto.Telefono, TextoNoEncontrado, ct: ct);
            return true;
        }

        if (turno)
        {
            await whatsApp.EnviarTexto(negocio, contacto.Telefono, TextoTurno(RecordatoriosService.Descripcion(vehiculo)), ct: ct);
            return true;
        }

        var hoy = HoyLocal(negocio);
        await db.Vehiculos.Where(v => v.Id == vehiculoId && v.NegocioId == negocio.Id && v.ContactoId == contacto.Id)
            .ExecuteUpdateAsync(v => v.SetProperty(x => x.UltimoService, hoy), ct);
        log.LogInformation("Service registrado por el cliente en el negocio {NegocioId}", negocio.Id);
        await whatsApp.EnviarTexto(negocio, contacto.Telefono, TextoHecho, ct: ct);
        return true;
    }

    private DateOnly HoyLocal(Negocio negocio)
    {
        var utc = reloj.GetUtcNow();
        try { return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.FindSystemTimeZoneById(negocio.ZonaHoraria)).DateTime); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return DateOnly.FromDateTime(utc.UtcDateTime); }
    }
}
