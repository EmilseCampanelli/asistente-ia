namespace Asistente.Api.Panel;

/// <summary>
/// Negocio del usuario que llama a un endpoint del panel. La implementación real (JWT de Supabase y
/// <c>staff.usuario_id</c>) llega con 004-panel A-02; hasta entonces <see cref="SinAutenticacion"/> deja los
/// endpoints cerrados (401) para no exponer envíos de WhatsApp sin login.
/// </summary>
public interface INegocioActual
{
    Task<Guid?> ObtenerNegocioId(HttpContext http, CancellationToken ct);
}

public class SinAutenticacion : INegocioActual
{
    public Task<Guid?> ObtenerNegocioId(HttpContext http, CancellationToken ct) => Task.FromResult<Guid?>(null);
}
