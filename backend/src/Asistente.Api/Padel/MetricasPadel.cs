using Asistente.Api.Datos;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Padel;

/// <summary>Números de la semana propios de pádel para <c>GET /api/inicio</c> (A2).</summary>
public static class MetricasPadel
{
    public static async Task<object> Semana(AppDbContext db, Guid negocioId, DateTime desde, CancellationToken ct)
    {
        var turnos = db.TurnosLiberados.AsNoTracking().Where(t => t.NegocioId == negocioId && t.CreadoEn >= desde && t.Estado != "borrador");
        return new
        {
            turnosOfrecidos = await turnos.CountAsync(ct),
            turnosTomados = await turnos.CountAsync(t => t.Estado == "tomado", ct)
        };
    }
}
