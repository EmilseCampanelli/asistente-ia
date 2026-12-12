using Asistente.Api.Datos;
using Asistente.Api.Padel;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Panel;

/// <summary>
/// Pantalla de inicio (A2): lo que necesita acción (pedidos pendientes y conversaciones derivadas sin responder) y los
/// números de los últimos 7 días. Consultas simples sobre las tablas existentes.
/// </summary>
public class Inicio(AppDbContext db, TimeProvider reloj)
{
    public async Task<IResult> Ver(UsuarioActual usuario, CancellationToken ct)
    {
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var desde = ahora.AddDays(-7);
        var negocio = usuario.NegocioId;

        var solicitudes = db.Solicitudes.AsNoTracking().Where(s => s.NegocioId == negocio);
        var pendientes = await solicitudes.CountAsync(s => s.Estado == "pendiente", ct);

        // Misma definición que en la lista de conversaciones: derivada y sin mensaje de persona posterior al último del cliente.
        var derivadas = await db.Contactos.AsNoTracking()
            .Where(c => c.NegocioId == negocio && c.PausadoHasta > ahora
                && db.Mensajes.Any(m => m.NegocioId == negocio && m.Telefono == c.Telefono))
            .Select(c => new
            {
                UltimoCliente = db.Mensajes.Where(m => m.NegocioId == negocio && m.Telefono == c.Telefono && m.Rol == "cliente")
                    .Max(m => (DateTime?)m.CreadoEn),
                UltimaPersona = db.Mensajes.Where(m => m.NegocioId == negocio && m.Telefono == c.Telefono && m.Rol == "persona")
                    .Max(m => (DateTime?)m.CreadoEn)
            })
            .ToListAsync(ct);
        var sinResponder = derivadas.Count(d => d.UltimaPersona is null || d.UltimaPersona < d.UltimoCliente);

        var atendidas = await db.Mensajes.AsNoTracking()
            .Where(m => m.NegocioId == negocio && m.Rol == "bot" && m.CreadoEn >= desde)
            .Select(m => m.Telefono).Distinct().CountAsync(ct);

        var semana = new
        {
            conversacionesAtendidas = atendidas,
            pedidos = new
            {
                creados = await solicitudes.CountAsync(s => s.CreadoEn >= desde, ct),
                confirmados = await solicitudes.CountAsync(s => s.Estado == "confirmada" && s.ResueltoEn >= desde, ct),
                rechazados = await solicitudes.CountAsync(s => s.Estado == "rechazada" && s.ResueltoEn >= desde, ct)
            },
            padel = usuario.Tipo == "padel" ? await MetricasPadel.Semana(db, negocio, desde, ct) : null
        };

        return Results.Ok(new
        {
            tipo = usuario.Tipo,
            pendientes = new { pedidosDeTurno = pendientes, conversacionesSinResponder = sinResponder },
            semana
        });
    }
}
