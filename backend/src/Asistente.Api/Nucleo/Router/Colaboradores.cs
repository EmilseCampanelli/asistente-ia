namespace Asistente.Api.Nucleo.Router;

/// <summary>Manejo de botones de una vertical (por ejemplo <c>tomar:&lt;id&gt;</c>). Sin IA.</summary>
public interface IManejadorBotones
{
    /// <summary>Tipo de negocio al que atiende: padel | taller.</summary>
    string TipoNegocio { get; }

    /// <summary>Devuelve true si el botón era suyo y lo resolvió.</summary>
    Task<bool> Manejar(Negocio negocio, Contacto contacto, string botonId, CancellationToken ct);
}

/// <summary>Conversación con la IA (prompt y tools de la vertical). Implementación: <c>Nucleo/IA/ConversadorIA</c>.</summary>
public interface IConversadorIA
{
    Task Responder(Negocio negocio, Contacto contacto, Mensaje mensaje, CancellationToken ct);
}

/// <summary>Alerta al staff. Implementación: <c>Nucleo/Alertas/AlertasStaff</c>.</summary>
public interface IAlertasStaff
{
    Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct);
}
