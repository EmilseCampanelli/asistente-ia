using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Router;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

namespace Asistente.Api.Padel;

/// <summary>Franja en que el jugador suele jugar. Día en español ("lunes"), horas HH:mm.</summary>
public record FranjaAviso(
    [property: Description("Día de la semana en español: lunes, martes, miércoles, jueves, viernes, sábado o domingo.")] string Dia,
    [property: Description("Hora desde, HH:mm (24 h).")] string Desde,
    [property: Description("Hora hasta, HH:mm (24 h).")] string Hasta);

/// <summary>
/// Tools de pádel. <c>crear_solicitud_turno</c>: valida el pedido contra el horario del club, crea la solicitud pendiente
/// y alerta al staff. Nunca confirma nada: el club confirma desde el panel.
/// </summary>
public class ToolsPadel(AppDbContext db, IAlertasStaff alertas, IConfiguration config, TimeProvider reloj)
{
    public const string NombreCrearSolicitud = "crear_solicitud_turno";
    public const string NombreGuardarAvisos = "guardar_preferencias_avisos";
    public const int MaxFranjas = 14;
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

    /// <summary>
    /// Solo se ofrece a quien todavía no aceptó y no se dio de baja: así no se le vuelve a ofrecer a quien ya decidió
    /// (la baja es un "no" explícito y se respeta).
    /// </summary>
    public AIFunction? GuardarPreferenciasAvisos(Contacto contacto)
    {
        if (contacto.AceptaAvisos || contacto.BajaEn is not null) return null;
        return AIFunctionFactory.Create(
            ([Description("true solo si el jugador dijo que sí quiere recibir avisos de turnos libres.")] bool acepta,
             [Description("Días y horarios en que suele jugar. Obligatorio si acepta.")] FranjaAviso[]? franjas,
             CancellationToken ct) => GuardarAvisos(contacto.Id, acepta, franjas ?? [], ct),
            NombreGuardarAvisos,
            "Guarda que el jugador acepta avisos de turnos libres y los días y horarios en que suele jugar. Usala solo cuando el jugador respondió que sí.");
    }

    public async Task<string> GuardarAvisos(Guid contactoId, bool acepta, IReadOnlyList<FranjaAviso> franjas, CancellationToken ct)
    {
        if (!acepta)
            return "No se guardó nada: el jugador no quiere avisos. Respondele que no hay problema y no insistas.";
        if (franjas.Count is 0 or > MaxFranjas)
            return $"Error: pedile al jugador en qué días y horarios suele jugar (de 1 a {MaxFranjas} franjas) y volvé a intentar.";

        var nuevas = new List<Preferencia>();
        foreach (var f in franjas)
        {
            if (!DiaDeSemana(f.Dia, out var dia))
                return "Error: el día no es válido. Usá lunes, martes, miércoles, jueves, viernes, sábado o domingo.";
            if (!TimeOnly.TryParseExact(f.Desde, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var desde)
                || !TimeOnly.TryParseExact(f.Hasta, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var hasta))
                return "Error: las horas tienen que ser HH:mm (24 h). Pedile al jugador el horario y volvé a intentar.";
            if (desde >= hasta)
                return "Error: la hora de inicio tiene que ser anterior a la de fin. Pedile al jugador el horario y volvé a intentar.";
            nuevas.Add(new Preferencia { Id = Guid.NewGuid(), ContactoId = contactoId, DiaSemana = dia, HoraDesde = desde, HoraHasta = hasta });
        }

        var contacto = await db.Contactos.FirstOrDefaultAsync(c => c.Id == contactoId, ct);
        if (contacto is null) return "Error: no se encontró al contacto.";
        if (contacto.BajaEn is not null)
            return "No se guardó nada: el jugador se dio de baja de los avisos. No se los ofrezcas.";

        db.Preferencias.RemoveRange(await db.Preferencias.Where(p => p.ContactoId == contactoId).ToListAsync(ct));
        db.Preferencias.AddRange(nuevas);
        contacto.AceptaAvisos = true;
        contacto.AceptaAvisosEn = reloj.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        return "Listo, quedó anotado. Confirmale al jugador que le vas a avisar cuando se libere un turno en esos horarios y que puede escribir BAJA cuando quiera.";
    }

    private static bool DiaDeSemana(string? texto, out short dia)
    {
        var t = (texto ?? "").Trim().ToLowerInvariant().Replace('á', 'a').Replace('é', 'e');
        dia = (short)Array.IndexOf(["domingo", "lunes", "martes", "miercoles", "jueves", "viernes", "sabado"], t);
        return dia >= 0;
    }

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
