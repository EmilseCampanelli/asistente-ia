using System.Globalization;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Padel;

public record PedidoTurnoLiberado(string? Cancha, string? Fecha, string? Hora);

/// <summary>
/// Turnos liberados (P3): candidatos, crear y avisar, cancelar y listar. Todo se limita al negocio recibido.
/// Las reglas (consentimiento, topes, vencimiento) las resuelve el código; la IA no interviene.
/// </summary>
public class TurnosLiberados(AppDbContext db, ClienteWhatsApp whatsApp, TimeProvider reloj, ILogger<TurnosLiberados> log)
{
    public const string PlantillaTurnoLiberado = "turno_liberado";
    public const string PrefijoBotonTomar = "tomar:";
    public const int MaxAvisosPorTurnoPorDefecto = 20;
    public const int MaxAvisosPorDiaPorDefecto = 1;
    public const int VenceMinAntesPorDefecto = 60;

    private static readonly CultureInfo Es = new("es-AR");

    public async Task<IResult> Candidatos(Negocio negocio, PedidoTurnoLiberado pedido, CancellationToken ct)
    {
        var (turno, error) = Validar(negocio, pedido);
        if (error is not null) return error;

        var total = (await BuscarCandidatos(negocio, turno!.Value.Fecha, turno.Value.Hora, int.MaxValue, ct)).Total;
        var tope = Config(negocio).MaxAvisosPorTurno;
        return Results.Ok(new { candidatos = total, seEnviarian = Math.Min(total, tope), tope });
    }

    public async Task<IResult> CrearYAvisar(Negocio negocio, PedidoTurnoLiberado pedido, CancellationToken ct)
    {
        var (turno, error) = Validar(negocio, pedido);
        if (error is not null) return error;
        var (fecha, hora, cancha) = turno!.Value;

        var config = Config(negocio);
        var venceEn = ALocalAUtc(negocio, fecha.ToDateTime(hora)).AddMinutes(-config.VenceMinAntes);
        if (venceEn <= reloj.GetUtcNow().UtcDateTime)
            return Error(400, "Ya no hay tiempo para ofrecer este turno: faltan menos de lo que tarda en vencer el ofrecimiento.");

        var (elegidos, _) = await BuscarCandidatos(negocio, fecha, hora, config.MaxAvisosPorTurno, ct);
        if (elegidos.Count == 0)
            return Error(409, "No hay jugadores para avisar en ese horario. No se creó el turno.");

        var ahora = reloj.GetUtcNow().UtcDateTime;
        var liberado = new TurnoLiberado
        {
            Id = Guid.NewGuid(), NegocioId = negocio.Id, Cancha = cancha, Fecha = fecha, Hora = hora,
            Estado = "ofrecido", VenceEn = venceEn, CreadoEn = ahora
        };
        db.TurnosLiberados.Add(liberado);
        // Las ofertas se crean antes de enviar: el primer "Lo quiero" puede llegar enseguida.
        db.Ofertas.AddRange(elegidos.Select(c => new Oferta { TurnoLiberadoId = liberado.Id, ContactoId = c.Id, EnviadoEn = ahora }));
        await db.SaveChangesAsync(ct);

        var parametros = new[] { cancha, fecha.ToString("dddd dd/MM", Es), hora.ToString("HH:mm") };
        var enviados = 0;
        foreach (var contacto in elegidos)
        {
            string? id = null;
            try
            {
                id = await whatsApp.EnviarPlantilla(negocio, contacto.Telefono, PlantillaTurnoLiberado, parametros,
                    payloadBoton: PrefijoBotonTomar + liberado.Id, ct: ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning("No se pudo enviar el aviso del turno {Numero} a un jugador: {Error}", liberado.Numero, ex.GetType().Name);
            }

            if (id is null)
                db.Ofertas.Remove(await db.Ofertas.SingleAsync(o => o.TurnoLiberadoId == liberado.Id && o.ContactoId == contacto.Id, ct));
            else
                enviados++;
        }

        if (enviados == 0) liberado.Estado = "cancelado";
        await db.SaveChangesAsync(ct);
        log.LogInformation("Turno liberado {Numero} del negocio {NegocioId}: {Enviados} avisos enviados", liberado.Numero, negocio.Id, enviados);

        return enviados == 0
            ? Error(409, "No se pudo avisar a ningún jugador. El turno quedó cancelado.")
            : Results.Created($"/api/padel/turnos-liberados/{liberado.Id}", new { id = liberado.Id, numero = liberado.Numero, estado = liberado.Estado, enviados });
    }

    public async Task<IResult> Cancelar(Negocio negocio, Guid id, CancellationToken ct)
    {
        var liberado = await db.TurnosLiberados.SingleOrDefaultAsync(t => t.Id == id && t.NegocioId == negocio.Id, ct);
        if (liberado is null) return Results.NotFound();
        if (liberado.Estado is not ("borrador" or "ofrecido"))
            return Error(409, $"No se puede cancelar un turno en estado {liberado.Estado}.");

        liberado.Estado = "cancelado";
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { id = liberado.Id, estado = liberado.Estado });
    }

    public async Task<IResult> Listar(Negocio negocio, string? desde, CancellationToken ct)
    {
        DateOnly desdeFecha;
        if (string.IsNullOrWhiteSpace(desde))
            desdeFecha = DateOnly.FromDateTime(AhoraLocal(negocio));
        else if (!DateOnly.TryParseExact(desde, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out desdeFecha))
            return Error(400, "El parámetro desde tiene que ser aaaa-mm-dd.");

        var lista = await db.TurnosLiberados.AsNoTracking()
            .Where(t => t.NegocioId == negocio.Id && t.Fecha >= desdeFecha)
            .OrderBy(t => t.Fecha).ThenBy(t => t.Hora)
            .Select(t => new
            {
                t.Id, t.Numero, t.Cancha, t.Fecha, t.Hora, t.Estado, t.VenceEn,
                TomadoPor = t.Tomador == null ? null : t.Tomador.Nombre ?? t.Tomador.Telefono,
                Ofertas = db.Ofertas.Count(o => o.TurnoLiberadoId == t.Id)
            })
            .ToListAsync(ct);
        return Results.Ok(lista);
    }

    /// <summary>Contactos con avisos aceptados y sin baja, con una preferencia que incluye la hora y sin superar el tope diario. Al azar.</summary>
    private async Task<(List<Contacto> Elegidos, int Total)> BuscarCandidatos(Negocio negocio, DateOnly fecha, TimeOnly hora, int tope, CancellationToken ct)
    {
        var dia = (short)fecha.DayOfWeek;
        var config = Config(negocio);

        var candidatos = await db.Contactos.AsNoTracking()
            .Where(c => c.NegocioId == negocio.Id && c.AceptaAvisos && c.BajaEn == null)
            .Where(c => db.Preferencias.Any(p => p.ContactoId == c.Id && p.DiaSemana == dia && p.HoraDesde <= hora && hora < p.HoraHasta))
            .ToListAsync(ct);

        // Tope por día: avisos ya enviados hoy (día de la zona del negocio).
        var inicioDia = ALocalAUtc(negocio, AhoraLocal(negocio).Date);
        var ids = candidatos.Select(c => c.Id).ToList();
        var yaAvisados = (await db.Ofertas.AsNoTracking()
                .Where(o => ids.Contains(o.ContactoId) && o.EnviadoEn >= inicioDia && o.EnviadoEn < inicioDia.AddDays(1))
                .GroupBy(o => o.ContactoId)
                .Select(g => new { Id = g.Key, Cantidad = g.Count() })
                .ToListAsync(ct))
            .ToDictionary(x => x.Id, x => x.Cantidad);

        var disponibles = candidatos.Where(c => yaAvisados.GetValueOrDefault(c.Id) < config.MaxAvisosPorDia).ToList();
        var elegidos = disponibles.OrderBy(_ => Random.Shared.Next()).Take(tope).ToList();
        return (elegidos, disponibles.Count);
    }

    private ((DateOnly Fecha, TimeOnly Hora, string Cancha)? Turno, IResult? Error) Validar(Negocio negocio, PedidoTurnoLiberado pedido)
    {
        if (!DateOnly.TryParseExact(pedido.Fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
            return (null, Error(400, "La fecha tiene que ser aaaa-mm-dd."));
        if (!TimeOnly.TryParseExact(pedido.Hora, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var hora))
            return (null, Error(400, "La hora tiene que ser HH:mm."));
        var cancha = pedido.Cancha?.Trim();
        if (string.IsNullOrEmpty(cancha))
            return (null, Error(400, "Falta la cancha."));

        var canchas = Canchas(negocio);
        if (canchas.Count > 0)
        {
            var oficial = canchas.FirstOrDefault(c => string.Equals(c, cancha, StringComparison.OrdinalIgnoreCase));
            if (oficial is null) return (null, Error(400, "Esa cancha no figura en el club."));
            cancha = oficial;
        }

        if (fecha.ToDateTime(hora) <= AhoraLocal(negocio))
            return (null, Error(400, "El turno tiene que ser en el futuro."));
        return ((fecha, hora, cancha), null);
    }

    private static IResult Error(int estado, string mensaje) => Results.Json(new { error = mensaje }, statusCode: estado);

    private record ConfigClub(int MaxAvisosPorTurno, int MaxAvisosPorDia, int VenceMinAntes);

    private static ConfigClub Config(Negocio negocio)
    {
        try
        {
            using var doc = JsonDocument.Parse(negocio.Config);
            int Leer(string clave, int porDefecto) =>
                doc.RootElement.TryGetProperty(clave, out var v) && v.TryGetInt32(out var n) && n > 0 ? n : porDefecto;
            return new ConfigClub(Leer("max_avisos_por_turno", MaxAvisosPorTurnoPorDefecto),
                Leer("max_avisos_por_dia_por_jugador", MaxAvisosPorDiaPorDefecto), Leer("vence_min_antes", VenceMinAntesPorDefecto));
        }
        catch (JsonException)
        {
            return new ConfigClub(MaxAvisosPorTurnoPorDefecto, MaxAvisosPorDiaPorDefecto, VenceMinAntesPorDefecto);
        }
    }

    private static List<string> Canchas(Negocio negocio)
    {
        try
        {
            using var doc = JsonDocument.Parse(negocio.Info);
            return doc.RootElement.TryGetProperty("canchas", out var c) && c.ValueKind == JsonValueKind.Array
                ? c.EnumerateArray().Select(x => x.GetString()).OfType<string>().ToList()
                : [];
        }
        catch (JsonException) { return []; }
    }

    private static TimeZoneInfo Zona(Negocio negocio)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(negocio.ZonaHoraria); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }

    private DateTime AhoraLocal(Negocio negocio) => TimeZoneInfo.ConvertTime(reloj.GetUtcNow(), Zona(negocio)).DateTime;

    private static DateTime ALocalAUtc(Negocio negocio, DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zona(negocio));
}
