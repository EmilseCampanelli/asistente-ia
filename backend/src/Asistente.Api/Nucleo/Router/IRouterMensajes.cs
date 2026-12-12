namespace Asistente.Api.Nucleo.Router;

/// <summary>Decide qué hacer con un mensaje entrante. La implementación real llega en N-07.</summary>
public interface IRouterMensajes
{
    Task Procesar(Mensaje mensaje, Negocio negocio, IServiceProvider servicios, CancellationToken ct);
}

/// <summary>Router provisorio hasta N-07: no responde nada, solo deja registrado que el mensaje pasó por acá.</summary>
public class RouterPendiente(ILogger<RouterPendiente> log) : IRouterMensajes
{
    public Task Procesar(Mensaje mensaje, Negocio negocio, IServiceProvider servicios, CancellationToken ct)
    {
        log.LogInformation("Mensaje {MensajeId} sin router todavía (N-07)", mensaje.Id);
        return Task.CompletedTask;
    }
}
