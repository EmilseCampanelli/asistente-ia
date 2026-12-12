using Asistente.Api.Datos;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Tareas;

/// <summary>
/// Pasa a <c>vencido</c> los turnos liberados en estado <c>ofrecido</c> cuya <c>vence_en</c> ya pasó (spec 002, caso 9).
/// Corre al arrancar y después cada 15 minutos. El botón "Lo quiero" ya rechaza por <c>vence_en</c> sin esperar a esta tarea;
/// acá solo se deja el estado al día para el panel. Es idempotente: correrla dos veces no cambia nada.
/// </summary>
public class VencerTurnosLiberados(IServiceScopeFactory scopes, TimeProvider reloj, ILogger<VencerTurnosLiberados> log) : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var temporizador = new PeriodicTimer(Intervalo, reloj);
        try
        {
            do
            {
                try { await Vencer(ct); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Un error pasajero (por ejemplo la base caída) no debe frenar la tarea: se reintenta en el próximo ciclo.
                    log.LogError("No se pudieron vencer los turnos liberados: {Error}", ex.GetType().Name);
                }
            }
            while (await temporizador.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    /// <summary>Una pasada. Devuelve cuántos turnos pasaron a vencido.</summary>
    public async Task<int> Vencer(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ahora = reloj.GetUtcNow().UtcDateTime;

        // UPDATE condicional: si alguien lo toma o lo cancela justo ahora, no se pisa.
        var cantidad = await db.TurnosLiberados
            .Where(t => t.Estado == "ofrecido" && t.VenceEn <= ahora)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Estado, "vencido"), ct);

        if (cantidad > 0) log.LogInformation("Turnos liberados vencidos: {Cantidad}", cantidad);
        return cantidad;
    }
}
