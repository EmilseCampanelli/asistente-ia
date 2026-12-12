using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.Router;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

namespace Asistente.Api.Taller;

/// <summary>
/// Tools de taller. <c>consultar_estado_vehiculo</c> no recibe datos de la IA: el contacto y el negocio quedan atados
/// a la tool al crearla, así que solo puede devolver vehículos de quien escribe (nunca de otro cliente).
/// <c>guardar_diagnostico</c> guarda el pre-diagnóstico (máximo 3 causas) y alerta al staff; el código, no la IA,
/// garantiza que un síntoma de riesgo quede con urgencia alta.
/// </summary>
public class ToolsTaller(AppDbContext db, IAlertasStaff alertas, IConfiguration config, TimeProvider reloj)
{
    public const string NombreConsultarEstado = "consultar_estado_vehiculo";
    public const string NombreGuardarDiagnostico = "guardar_diagnostico";
    public const int MaxCausas = 3;
    private const int MaxTexto = 1000;
    private static readonly string[] Urgencias = ["alta", "media", "baja"];

    // Síntomas de riesgo de la spec (T3), sin tildes y en minúsculas. Si aparecen, la urgencia sube a alta.
    private static readonly string[] SintomasDeRiesgo =
    [
        "freno", "frena", "pedal", "direccion", "volante duro", "humo", "quemado", "quema",
        "pierde", "perdida de", "gotea", "charco", "temperatura", "recalienta", "hierve", "luz roja", "testigo rojo"
    ];

    public const string NombreCrearSolicitud = "crear_solicitud_turno";
    public const string TextoAlCliente = "Le paso tu pedido al taller, te confirmamos el turno en breve.";
    private static readonly string[] Motivos = ["service", "diagnostico"];

    public AIFunction CrearSolicitudTurno(Negocio negocio, Contacto contacto) =>
        AIFunctionFactory.Create(
            ([Description("Fecha pedida en formato aaaa-mm-dd.")] string fecha,
             [Description("Hora pedida en formato HH:mm (24 h), si el cliente la dijo.")] string? hora,
             [Description("Motivo del turno: service (mantenimiento) o diagnostico (revisar un problema).")] string motivo,
             [Description("Patente del vehículo, solo si el cliente la dijo.")] string? patente,
             CancellationToken ct) => CrearSolicitud(negocio, contacto, fecha, hora, motivo, patente, ct),
            NombreCrearSolicitud,
            "Crea el pedido de turno pendiente y avisa al taller. Usala solo cuando el cliente ya confirmó día, hora y motivo. No reserva nada: el taller confirma.");

    public async Task<string> CrearSolicitud(Negocio negocio, Contacto contacto, string? fecha, string? hora, string? motivo, string? patente, CancellationToken ct)
    {
        var motivoNormal = (motivo ?? "").Trim().ToLowerInvariant().Replace("ó", "o");
        if (!Motivos.Contains(motivoNormal))
            return "Error: el motivo tiene que ser service o diagnostico. Preguntale al cliente si es por un service o por un problema del auto y volvé a intentar.";
        if (!DateOnly.TryParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
            return "Error: la fecha no es válida. Pedile al cliente el día y volvé a intentar.";
        TimeOnly? horaInicio = null;
        if (!string.IsNullOrWhiteSpace(hora))
        {
            if (!TimeOnly.TryParseExact(hora.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var h))
                return "Error: la hora no es válida. Pedile al cliente la hora y volvé a intentar.";
            horaInicio = h;
        }

        var ahora = AhoraEnZona(negocio);
        if (dia.ToDateTime(horaInicio ?? TimeOnly.MaxValue) <= ahora)
            return "No se creó el pedido: esa fecha y hora ya pasaron. Decíselo al cliente y preguntale otra.";

        using var info = JsonDocument.Parse(string.IsNullOrWhiteSpace(negocio.Info) ? "{}" : negocio.Info);
        if (!DentroDelHorario(info.RootElement, dia, horaInicio, out var horarioDelDia))
            return $"No se creó el pedido: el taller está cerrado a esa hora o ese día (horario ese día: {horarioDelDia ?? "cerrado o sin cargar"}). Decíselo al cliente y preguntale otro día u hora.";

        // Solo se asocia el vehículo si es de este cliente.
        Guid? vehiculoId = null;
        var patenteNormal = Vehiculos.NormalizarPatente(patente);
        if (!string.IsNullOrEmpty(patenteNormal))
            vehiculoId = await db.Vehiculos.AsNoTracking()
                .Where(v => v.NegocioId == negocio.Id && v.ContactoId == contacto.Id && v.Patente == patenteNormal)
                .Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct);

        var solicitud = new Solicitud
        {
            Id = Guid.NewGuid(), NegocioId = negocio.Id, ContactoId = contacto.Id, Fecha = dia, Hora = horaInicio,
            Detalle = JsonSerializer.Serialize(new { motivo = motivoNormal, vehiculo_id = vehiculoId }),
            Estado = "pendiente", CreadoEn = reloj.GetUtcNow().UtcDateTime
        };
        db.Solicitudes.Add(solicitud);
        await db.SaveChangesAsync(ct);

        var cuando = dia.ToString("dddd dd/MM", new CultureInfo("es-AR")) + (horaInicio is { } hi ? $" {hi:HH:mm}" : "");
        var textoStaff = $"Nuevo pedido de turno #{solicitud.Numero}: {cuando}, {(motivoNormal == "service" ? "service" : "diagnóstico")}"
            + (vehiculoId is not null ? $" ({patenteNormal})." : ".");
        await alertas.AlertarStaff(negocio, textoStaff, $"{config["Panel:Url"] ?? "http://localhost:5173"}/solicitudes", ct);

        return $"Pedido creado como pendiente (no está reservado). Respondele al cliente exactamente: \"{TextoAlCliente}\" Nunca digas que quedó reservado ni confirmado."
            + (!string.IsNullOrEmpty(patenteNormal) && vehiculoId is null ? " Esa patente no figura a su nombre: el taller lo va a ver al confirmar." : "");
    }

    private DateTime AhoraEnZona(Negocio negocio)
    {
        var utc = reloj.GetUtcNow();
        try { return TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.FindSystemTimeZoneById(negocio.ZonaHoraria)).DateTime; }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return utc.UtcDateTime; }
    }

    /// <summary>
    /// El horario del taller se lee de <c>info.horario</c>, con claves "lun-vie", "sab", "dom" o "sab-dom". Un día sin clave es
    /// un día cerrado. Sin hora, alcanza con que abra ese día; con hora, tiene que caer antes del cierre.
    /// </summary>
    private static bool DentroDelHorario(JsonElement info, DateOnly dia, TimeOnly? hora, out string? horarioDelDia)
    {
        horarioDelDia = null;
        if (!info.TryGetProperty("horario", out var horario) || horario.ValueKind != JsonValueKind.Object) return false;
        string[] claves = dia.DayOfWeek switch
        {
            DayOfWeek.Saturday => ["sab", "sab-dom"],
            DayOfWeek.Sunday => ["dom", "sab-dom"],
            _ => ["lun-vie"]
        };
        foreach (var clave in claves)
            if (horario.TryGetProperty(clave, out var rango) && rango.ValueKind == JsonValueKind.String) { horarioDelDia = rango.GetString(); break; }

        var partes = horarioDelDia?.Split('-');
        if (partes is not { Length: 2 } || !Minutos(partes[0], out var abre) || !Minutos(partes[1], out var cierra)) return false;
        if (hora is null) return true;
        var desde = hora.Value.Hour * 60 + hora.Value.Minute;
        return desde >= abre && desde < cierra;
    }

    private static bool Minutos(string texto, out int minutos)
    {
        minutos = 0;
        var p = texto.Trim().Split(':');
        if (p.Length != 2 || !int.TryParse(p[0], out var h) || !int.TryParse(p[1], out var m)) return false;
        minutos = h * 60 + m;
        return true;
    }

    public AIFunction GuardarDiagnostico(Negocio negocio, Contacto contacto) =>
        AIFunctionFactory.Create(
            ([Description("Síntomas que contó el cliente, en pocas palabras.")] string sintomas,
             [Description("Causas posibles, de 1 a 3, cada una redactada como posibilidad (nunca como certeza).")] string[] causas_posibles,
             [Description("Urgencia: alta, media o baja. Alta ante cualquier síntoma de riesgo (frenos, dirección, humo, olor a quemado, pérdida de líquidos, temperatura alta, luz roja).")] string urgencia,
             [Description("Resumen corto para el mecánico: qué pasa, desde cuándo, luces, km. Sin precios.")] string resumen,
             [Description("Patente del vehículo, solo si el cliente la dijo.")] string? patente,
             CancellationToken ct) => GuardarDiagnosticoAsync(negocio, contacto, sintomas, causas_posibles, urgencia, resumen, patente, ct),
            NombreGuardarDiagnostico,
            "Guarda el diagnóstico inicial (causas posibles y urgencia) y avisa al taller. Usala una sola vez, cuando ya tengas datos suficientes y antes de responderle al cliente con las causas posibles.");

    public async Task<string> GuardarDiagnosticoAsync(Negocio negocio, Contacto contacto, string? sintomas, string[]? causas,
        string? urgencia, string? resumen, string? patente, CancellationToken ct)
    {
        sintomas = sintomas?.Trim();
        resumen = resumen?.Trim();
        var listaCausas = (causas ?? []).Select(c => c?.Trim() ?? "").Where(c => c.Length > 0).ToList();
        var nivel = (urgencia ?? "").Trim().ToLowerInvariant();

        if (string.IsNullOrEmpty(sintomas)) return "Error: faltan los síntomas. Preguntale al cliente qué le pasa al auto y volvé a intentar.";
        if (string.IsNullOrEmpty(resumen)) return "Error: falta el resumen. Armalo con lo que contó el cliente y volvé a intentar.";
        if (listaCausas.Count == 0) return "Error: indicá al menos una causa posible.";
        if (listaCausas.Count > MaxCausas) return $"Error: máximo {MaxCausas} causas posibles. Quedate con las más probables y volvé a intentar.";
        if (!Urgencias.Contains(nivel)) return "Error: la urgencia tiene que ser alta, media o baja.";
        if (sintomas.Length > MaxTexto || resumen.Length > MaxTexto || listaCausas.Any(c => c.Length > MaxTexto))
            return "Error: el texto es demasiado largo. Resumilo y volvé a intentar.";

        var subioPorRiesgo = nivel != "alta" && TieneSintomaDeRiesgo(sintomas, resumen);
        if (subioPorRiesgo) nivel = "alta";

        // Solo se asocia el vehículo si es de este cliente; si la patente no coincide se guarda sin vehículo.
        Guid? vehiculoId = null;
        var patenteNormal = Vehiculos.NormalizarPatente(patente);
        if (!string.IsNullOrEmpty(patenteNormal))
            vehiculoId = await db.Vehiculos.AsNoTracking()
                .Where(v => v.NegocioId == negocio.Id && v.ContactoId == contacto.Id && v.Patente == patenteNormal)
                .Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct);

        db.Diagnosticos.Add(new Diagnostico
        {
            Id = Guid.NewGuid(), NegocioId = negocio.Id, ContactoId = contacto.Id, VehiculoId = vehiculoId,
            Sintomas = sintomas, CausasPosibles = JsonSerializer.Serialize(listaCausas), Urgencia = nivel, Resumen = resumen,
            CreadoEn = reloj.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync(ct);

        var textoStaff = $"Nuevo diagnóstico inicial de un cliente, urgencia {nivel}"
            + (vehiculoId is not null ? $" ({patenteNormal})." : ".");
        await alertas.AlertarStaff(negocio, textoStaff, $"{config["Panel:Url"] ?? "http://localhost:5173"}/diagnosticos", ct);

        var instruccion = nivel == "alta"
            ? "Urgencia ALTA: decile con claridad que no maneje el auto y que lo lleve con grúa o lo consulte ya con el taller. "
            : "";
        return (subioPorRiesgo ? "Se subió la urgencia a alta porque hay un síntoma de riesgo. " : "")
            + $"Diagnóstico guardado y el taller ya fue avisado. {instruccion}Respondele al cliente con las causas posibles (siempre \"podría ser\"), la urgencia, una recomendación, la aclaración de que lo tiene que revisar un mecánico y la oferta de un turno. No des precios ni fechas.";
    }

    private static bool TieneSintomaDeRiesgo(params string[] textos)
    {
        var t = Normalizar(string.Join(' ', textos));
        return SintomasDeRiesgo.Any(t.Contains);
    }

    private static string Normalizar(string texto)
    {
        var d = texto.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
    }

    public AIFunction ConsultarEstadoVehiculo(Negocio negocio, Contacto contacto) =>
        AIFunctionFactory.Create(
            (CancellationToken ct) => ConsultarEstado(negocio.Id, contacto.Id, ct),
            NombreConsultarEstado,
            "Devuelve el estado actual de los vehículos del cliente que escribe y si están en el taller. Usala cuando pregunte por su auto (\"¿cómo va?\", \"¿está listo?\"). No necesita datos: siempre consulta solo los vehículos de este cliente.");

    public async Task<string> ConsultarEstado(Guid negocioId, Guid contactoId, CancellationToken ct)
    {
        var vehiculos = await db.Vehiculos.AsNoTracking()
            .Where(v => v.NegocioId == negocioId && v.ContactoId == contactoId)
            .OrderBy(v => v.Patente)
            .Select(v => new
            {
                v.Patente, v.Marca, v.Modelo,
                Estado = db.Ordenes.Where(o => o.VehiculoId == v.Id && o.Abierta).Select(o => o.Estado).FirstOrDefault()
            })
            .ToListAsync(ct);

        if (vehiculos.Count == 0)
            return "No hay vehículos cargados para este cliente. Decile que no lo encontrás a su nombre y ofrecé que lo contacte una persona del taller (derivar_a_humano). No des datos de ningún otro vehículo.";

        var sb = new StringBuilder("Estado de los vehículos del cliente:\n");
        foreach (var v in vehiculos)
        {
            var nombre = $"{v.Marca} {v.Modelo}".Trim();
            sb.Append($"- {(nombre.Length > 0 ? nombre + " " : "")}({v.Patente}): ");
            sb.AppendLine(v.Estado is not null && Vehiculos.EstadoEnPalabras.TryGetValue(v.Estado, out var palabras)
                ? palabras
                : "no tiene una orden abierta en el taller");
        }
        sb.Append("Respondé solo con esto. No agregues fechas de entrega ni precios: si te los piden, decí que no los tenés y ofrecé que lo contacte una persona del taller.");
        return sb.ToString();
    }
}
