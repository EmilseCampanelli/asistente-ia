using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Panel;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Padel;

public static class EndpointsPadel
{
    /// <summary>
    /// Endpoints de turnos liberados para el panel. El negocio sale siempre del usuario actual
    /// (<see cref="INegocioActual"/>), nunca de la URL ni del body.
    /// </summary>
    public static void MapEndpointsPadel(this WebApplication app)
    {
        var grupo = app.MapGroup("/api/padel/turnos-liberados");

        grupo.MapGet("", (HttpContext http, INegocioActual actual, AppDbContext db, TurnosLiberados turnos, string? desde, CancellationToken ct) =>
            ConNegocio(http, actual, db, ct, n => turnos.Listar(n, desde, ct)));

        grupo.MapPost("/candidatos", (HttpContext http, INegocioActual actual, AppDbContext db, TurnosLiberados turnos, PedidoTurnoLiberado pedido, CancellationToken ct) =>
            ConNegocio(http, actual, db, ct, n => turnos.Candidatos(n, pedido, ct)));

        grupo.MapPost("", (HttpContext http, INegocioActual actual, AppDbContext db, TurnosLiberados turnos, PedidoTurnoLiberado pedido, CancellationToken ct) =>
            ConNegocio(http, actual, db, ct, n => turnos.CrearYAvisar(n, pedido, ct)));

        grupo.MapPost("/{id:guid}/cancelar", (HttpContext http, INegocioActual actual, AppDbContext db, TurnosLiberados turnos, Guid id, CancellationToken ct) =>
            ConNegocio(http, actual, db, ct, n => turnos.Cancelar(n, id, ct)));

        var jugadores = app.MapGroup("/api/padel/jugadores");

        jugadores.MapGet("", (HttpContext http, INegocioActual actual, AppDbContext db, Jugadores servicio, CancellationToken ct) =>
            ConNegocio(http, actual, db, ct, n => servicio.Listar(n, ct)));

        jugadores.MapPut("/{id:guid}/preferencias", (HttpContext http, INegocioActual actual, AppDbContext db, Jugadores servicio, Guid id, EditarPreferencias pedido, CancellationToken ct) =>
            ConNegocio(http, actual, db, ct, n => servicio.EditarPreferencias(n, id, pedido, ct)));
    }

    private static async Task<IResult> ConNegocio(HttpContext http, INegocioActual actual, AppDbContext db, CancellationToken ct, Func<Negocio, Task<IResult>> accion)
    {
        var negocioId = await actual.ObtenerNegocioId(http, ct);
        if (negocioId is null) return Results.Unauthorized();
        var negocio = await db.Negocios.AsNoTracking().SingleOrDefaultAsync(n => n.Id == negocioId && n.Activo, ct);
        return negocio is null ? Results.Forbid() : await accion(negocio);
    }
}
