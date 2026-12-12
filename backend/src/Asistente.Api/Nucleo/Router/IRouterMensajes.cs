namespace Asistente.Api.Nucleo.Router;

/// <summary>Decide qué hacer con un mensaje entrante.</summary>
public interface IRouterMensajes
{
    Task Procesar(Mensaje mensaje, Negocio negocio, IServiceProvider servicios, CancellationToken ct);
}
