using System.Globalization;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Padel;

/// <summary>Franja de juego. <c>Dia</c>: 0 = domingo ... 6 = sábado. Horas en formato HH:mm.</summary>
public record FranjaJugador(int Dia, string? Desde, string? Hasta);

public record EditarPreferencias(List<FranjaJugador>? Franjas);

/// <summary>
/// Jugadores (contactos del negocio) y sus preferencias, para el panel. Editar las preferencias
/// no toca el consentimiento (acepta_avisos, baja_en): eso solo lo da el jugador por WhatsApp.
/// </summary>
public class Jugadores(AppDbContext db, ILogger<Jugadores> log)
{
    public const int MaxFranjas = 14;

    public async Task<IResult> Listar(Negocio negocio, CancellationToken ct)
    {
        var contactos = await db.Contactos.AsNoTracking()
            .Where(c => c.NegocioId == negocio.Id)
            .OrderBy(c => c.Nombre).ThenBy(c => c.Telefono)
            .ToListAsync(ct);
        var ids = contactos.Select(c => c.Id).ToList();
        var preferencias = (await db.Preferencias.AsNoTracking().Where(p => ids.Contains(p.ContactoId)).ToListAsync(ct))
            .ToLookup(p => p.ContactoId);

        return Results.Ok(contactos.Select(c => new
        {
            id = c.Id,
            nombre = c.Nombre,
            telefono = c.Telefono,
            aceptaAvisos = c.AceptaAvisos,
            aceptaAvisosEn = c.AceptaAvisosEn,
            bajaEn = c.BajaEn,
            recibeAvisos = c.AceptaAvisos && c.BajaEn is null,
            preferencias = preferencias[c.Id]
                .OrderBy(p => p.DiaSemana).ThenBy(p => p.HoraDesde)
                .Select(p => new { dia = (int)p.DiaSemana, desde = p.HoraDesde.ToString("HH:mm"), hasta = p.HoraHasta.ToString("HH:mm") })
        }));
    }

    public async Task<IResult> EditarPreferencias(Negocio negocio, Guid id, EditarPreferencias pedido, CancellationToken ct)
    {
        var existe = await db.Contactos.AnyAsync(c => c.Id == id && c.NegocioId == negocio.Id, ct);
        if (!existe) return Results.NotFound();

        var franjas = pedido.Franjas;
        if (franjas is null || franjas.Count > MaxFranjas)
            return Error($"Mandá la lista de franjas (hasta {MaxFranjas}; vacía para borrarlas todas).");

        var nuevas = new List<Preferencia>();
        foreach (var f in franjas)
        {
            if (f.Dia is < 0 or > 6) return Error("El día tiene que ir de 0 (domingo) a 6 (sábado).");
            if (!Hora(f.Desde, out var desde) || !Hora(f.Hasta, out var hasta)) return Error("Las horas tienen que tener formato HH:mm.");
            if (desde >= hasta) return Error("La hora de inicio tiene que ser anterior a la de fin.");
            nuevas.Add(new Preferencia { Id = Guid.NewGuid(), ContactoId = id, DiaSemana = (short)f.Dia, HoraDesde = desde, HoraHasta = hasta });
        }

        // Una sola grabación: borra las anteriores y crea las nuevas, o no hace nada.
        db.Preferencias.RemoveRange(await db.Preferencias.Where(p => p.ContactoId == id).ToListAsync(ct));
        db.Preferencias.AddRange(nuevas);
        await db.SaveChangesAsync(ct);

        log.LogInformation("Preferencias actualizadas: {Franjas} franjas, negocio {Negocio}", nuevas.Count, negocio.Id);
        return Results.Ok(new { id, franjas = nuevas.Count });
    }

    private static bool Hora(string? texto, out TimeOnly hora) =>
        TimeOnly.TryParseExact(texto, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out hora);

    private static IResult Error(string mensaje) => Results.BadRequest(new { error = mensaje });
}
