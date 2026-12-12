using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Router;
using Microsoft.Extensions.AI;

namespace Asistente.Api.Padel;

/// <summary>
/// Tool <c>crear_solicitud_turno</c>: valida el pedido contra el horario del club, crea la solicitud pendiente
/// y alerta al staff. Nunca confirma nada: el club confirma desde el panel.
/// </summary>
public class ToolsPadel(AppDbContext db, IAlertasStaff alertas, IConfiguration config, TimeProvider reloj)
{
    public const string NombreCrearSolicitud = "crear_solicitud_turno";
    public const int MaxJugadores = 4;
    public const string TextoAlJugador = "Le paso tu pedido al club, te confirmo en breve.";

    public AIFunction CrearSolicitudTurno(Negocio negocio, Contacto contacto) =>
        AIFunctionFactory.Create(
            ([Description("Fecha del turno en formato aaaa-mm-dd.")] string fecha,
             [Description("Hora de inicio en formato HH:mm (24 h).")] string hora,
             [Description("Cantidad de jugadores, de 1 a 4.")] int jugadores,
             [Description("Cancha pedida, solo si el jugador la eligió.")] string? cancha,
             CancellationToken ct) => CrearSolicitud(negocio, contacto, fecha, hora, jugadores, cancha, ct),
            NombreCrearSolicitud,
            "Crea el pedido de turno pendiente y avisa al club. Usala solo cuando el jugador ya confirmó día, hora y cantidad de jugadores.");

    public async Task<string> CrearSolicitud(Negocio negocio, Contacto contacto, string fecha, string hora, int jugadores, string? cancha, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
            return "Error: la fecha no es válida. Pedile al jugador el día y volvé a intentar.";
        if (!TimeOnly.TryParseExact(hora, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var horaInicio))
            return "Error: la hora no es válida. Pedile al jugador la hora y volvé a intentar.";
        if (jugadores is < 1 or > MaxJugadores)
            return $"Error: la cantidad de jugadores tiene que ser de 1 a {MaxJugadores}. Preguntale cuántos van a jugar.";

        var ahora = AhoraEnZona(negocio);
        if (dia.ToDateTime(horaInicio) <= ahora)
            return "No se creó el pedido: esa fecha y hora ya pasaron. Decíselo al jugador y preguntale otra.";

        using var info = JsonDocument.Parse(string.IsNullOrWhiteSpace(negocio.Info) ? "{}" : negocio.Info);
        var raiz = info.RootElement;

        if (!DentroDelHorario(raiz, dia, horaInicio, out var horarioDelDia))
            return $"No se creó el pedido: el club está cerrado a esa hora (horario ese día: {horarioDelDia ?? "sin cargar"}). Decíselo al jugador y preguntale otra hora.";

        string? canchaElegida = null;
        if (!string.IsNullOrWhiteSpace(cancha))
        {
            canchaElegida = CanchaDelClub(raiz, cancha.Trim());
            if (canchaElegida is null)
                return "No se creó el pedido: esa cancha no figura en el club. Preguntale qué cancha prefiere o si le da lo mismo.";
        }

        var solicitud = new Solicitud
        {
            Id = Guid.NewGuid(),
            NegocioId = negocio.Id,
            ContactoId = contacto.Id,
            Fecha = dia,
            Hora = horaInicio,
            Detalle = JsonSerializer.Serialize(new { jugadores, cancha = canchaElegida }),
            Estado = "pendiente",
            CreadoEn = reloj.GetUtcNow().UtcDateTime
        };
        db.Solicitudes.Add(solicitud);
        await db.SaveChangesAsync(ct);

        var textoStaff = $"Nuevo pedido de turno #{solicitud.Numero}: {dia.ToString("dddd dd/MM", new CultureInfo("es-AR"))} {horaInicio:HH:mm}, {jugadores} jugadores"
            + (canchaElegida is null ? "." : $", {canchaElegida}.");
        await alertas.AlertarStaff(negocio, textoStaff, $"{config["Panel:Url"] ?? "http://localhost:5173"}/solicitudes", ct);

        return $"Pedido creado como pendiente (no está reservado). Respondele al jugador exactamente: \"{TextoAlJugador}\" Nunca digas que quedó reservado.";
    }

    private DateTime AhoraEnZona(Negocio negocio)
    {
        var utc = reloj.GetUtcNow();
        try { return TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.FindSystemTimeZoneById(negocio.ZonaHoraria)).DateTime; }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return utc.UtcDateTime; }
    }

    /// <summary>El turno tiene que empezar y terminar dentro del horario del día ("lun-vie" o "sab-dom"; "24:00" es medianoche).</summary>
    private static bool DentroDelHorario(JsonElement info, DateOnly dia, TimeOnly inicio, out string? horarioDelDia)
    {
        horarioDelDia = null;
        if (!info.TryGetProperty("horario", out var horario) || horario.ValueKind != JsonValueKind.Object) return false;
        var clave = dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "sab-dom" : "lun-vie";
        if (!horario.TryGetProperty(clave, out var rango) || rango.ValueKind != JsonValueKind.String) return false;

        horarioDelDia = rango.GetString();
        var partes = horarioDelDia?.Split('-');
        if (partes is not { Length: 2 } || !Minutos(partes[0], out var abre) || !Minutos(partes[1], out var cierra)) return false;

        var duracion = info.TryGetProperty("duracion_turno_min", out var d) && d.TryGetInt32(out var min) ? min : 0;
        var desde = inicio.Hour * 60 + inicio.Minute;
        return desde >= abre && desde + duracion <= cierra;
    }

    private static bool Minutos(string texto, out int minutos)
    {
        minutos = 0;
        var p = texto.Trim().Split(':');
        if (p.Length != 2 || !int.TryParse(p[0], out var h) || !int.TryParse(p[1], out var m)) return false;
        minutos = h * 60 + m;
        return true;
    }

    private static string? CanchaDelClub(JsonElement info, string cancha)
    {
        if (!info.TryGetProperty("canchas", out var canchas) || canchas.ValueKind != JsonValueKind.Array) return null;
        return canchas.EnumerateArray()
            .Select(c => c.GetString())
            .FirstOrDefault(c => string.Equals(c, cancha, StringComparison.OrdinalIgnoreCase));
    }
}
