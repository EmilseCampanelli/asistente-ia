namespace Asistente.Api.Nucleo.Router;

/// <summary>Manejo de botones de una vertical (por ejemplo <c>tomar:&lt;id&gt;</c>). Sin IA.</summary>
public interface IManejadorBotones
{
    /// <summary>Tipo de negocio al que atiende: padel | taller.</summary>
    string TipoNegocio { get; }

    /// <summary>Devuelve true si el botón era suyo y lo resolvió.</summary>
    Task<bool> Manejar(Negocio negocio, Contacto contacto, string botonId, CancellationToken ct);
}

/// <summary>Conversación con la IA (prompt y tools de la vertical). La implementación real llega en N-08.</summary>
public interface IConversadorIA
{
    Task Responder(Negocio negocio, Contacto contacto, Mensaje mensaje, CancellationToken ct);
}

/// <summary>Alerta al staff. La implementación real (plantilla fuera de ventana, etc.) llega en N-09.</summary>
public interface IAlertasStaff
{
    Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct);
}

/// <summary>Provisorio hasta N-08: no responde nada.</summary>
public class ConversadorPendiente(ILogger<ConversadorPendiente> log) : IConversadorIA
{
    public Task Responder(Negocio negocio, Contacto contacto, Mensaje mensaje, CancellationToken ct)
    {
        log.LogInformation("Mensaje {MensajeId} sin conversador IA todavía (N-08)", mensaje.Id);
        return Task.CompletedTask;
    }
}

/// <summary>Provisorio hasta N-09: solo deja registro en el log.</summary>
public class AlertasStaffPendiente(ILogger<AlertasStaffPendiente> log) : IAlertasStaff
{
    public Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct)
    {
        log.LogInformation("Alerta al staff del negocio {NegocioId} sin implementar todavía (N-09)", negocio.Id);
        return Task.CompletedTask;
    }
}
