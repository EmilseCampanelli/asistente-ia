using Asistente.Api.Datos;
using Asistente.Api.Nucleo.Router;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Nucleo;

/// <summary>
/// Consume la cola de mensajes entrantes. Los mensajes del mismo teléfono se procesan uno a la vez y en orden
/// (cada teléfono tiene su propia cadena de tareas); teléfonos distintos van en paralelo.
/// Al arrancar, vuelve a encolar los mensajes de cliente sin procesar de las últimas 24 h.
/// </summary>
public class ProcesadorMensajes(
    ColaMensajes cola,
    IServiceScopeFactory scopes,
    TimeProvider reloj,
    ILogger<ProcesadorMensajes> log) : BackgroundService
{
    private readonly Dictionary<(Guid, string), Task> _cadenas = [];
    private readonly Lock _candado = new();

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await ReencolarPendientes(ct);

            await foreach (var id in cola.Lector.ReadAllAsync(ct))
                await Despachar(id, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }

        Task[] enCurso;
        lock (_candado) enCurso = [.. _cadenas.Values];
        await Task.WhenAll(enCurso);
    }

    private async Task ReencolarPendientes(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var desde = reloj.GetUtcNow().UtcDateTime.AddHours(-24);

        var ids = await db.Mensajes
            .Where(m => m.Rol == "cliente" && m.ProcesadoEn == null && m.CreadoEn >= desde)
            .OrderBy(m => m.CreadoEn)
            .Select(m => m.Id)
            .ToListAsync(ct);

        foreach (var id in ids) cola.Encolar(id);
        log.LogInformation("Reencolados {Cantidad} mensajes sin procesar", ids.Count);
    }

    private async Task Despachar(Guid id, CancellationToken ct)
    {
        (Guid, string)? clave;
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var m = await db.Mensajes.AsNoTracking()
                .Where(x => x.Id == id && x.ProcesadoEn == null)
                .Select(x => new { x.NegocioId, x.Telefono })
                .FirstOrDefaultAsync(ct);
            clave = m is null ? null : (m.NegocioId, m.Telefono);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError("No se pudo leer el mensaje {MensajeId}: {Error}", id, ex.GetType().Name);
            return;
        }

        if (clave is null) return; // ya procesado o inexistente (duplicado en la cola)

        lock (_candado)
        {
            var anterior = _cadenas.GetValueOrDefault(clave.Value, Task.CompletedTask);
            var nueva = EncadenarDespues(anterior, id, ct);
            _cadenas[clave.Value] = nueva;
            _ = nueva.ContinueWith(t =>
            {
                lock (_candado)
                    if (_cadenas.TryGetValue(clave.Value, out var actual) && actual == t)
                        _cadenas.Remove(clave.Value);
            }, TaskScheduler.Default);
        }
    }

    private async Task EncadenarDespues(Task anterior, Guid id, CancellationToken ct)
    {
        await anterior;
        await ProcesarUno(id, ct);
    }

    private async Task ProcesarUno(Guid id, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        try
        {
            var mensaje = await db.Mensajes.Include(m => m.Negocio).FirstOrDefaultAsync(m => m.Id == id, ct);
            if (mensaje is null || mensaje.ProcesadoEn is not null || mensaje.Negocio is null) return;

            var router = scope.ServiceProvider.GetRequiredService<IRouterMensajes>();
            await router.Procesar(mensaje, mensaje.Negocio, scope.ServiceProvider, ct);

            mensaje.ProcesadoEn = reloj.GetUtcNow().UtcDateTime;
            mensaje.Error = null;
            await db.SaveChangesAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Se está apagando: el mensaje queda sin procesar y se reprocesa al arrancar.
        }
        catch (Exception ex)
        {
            // Sin contenido ni datos personales en el log. Queda sin procesar: se reintenta al reiniciar.
            log.LogError("Falló el procesamiento del mensaje {MensajeId}: {Error}", id, ex.GetType().Name);
            await GuardarError(id, ex.GetType().Name);
        }
    }

    private async Task GuardarError(Guid id, string error)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Mensajes.Where(m => m.Id == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Error, error));
        }
        catch (Exception ex)
        {
            log.LogError("No se pudo guardar el error del mensaje {MensajeId}: {Error}", id, ex.GetType().Name);
        }
    }
}
