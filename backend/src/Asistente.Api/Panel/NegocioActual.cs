using Asistente.Api.Datos;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Panel;

/// <summary>
/// Negocio del usuario que llama a un endpoint del panel. Devuelve null si no hay login (el endpoint responde 401).
/// Nunca se toma el negocio de la URL ni del body.
/// </summary>
public interface INegocioActual
{
    Task<Guid?> ObtenerNegocioId(HttpContext http, CancellationToken ct);
}

/// <summary>Usuario del panel ya vinculado a un negocio: <c>staff.usuario_id</c> = <c>sub</c> del JWT.</summary>
public record UsuarioActual(Guid UsuarioId, Guid StaffId, string Nombre, string Rol, Guid NegocioId, string NegocioNombre, string Tipo)
{
    public bool EsDueno => Rol == "dueno";
}

/// <summary>Implementación real de <see cref="INegocioActual"/>: lee el usuario que dejó <see cref="UsuarioActualMiddleware"/>.</summary>
public class NegocioActualJwt : INegocioActual
{
    public Task<Guid?> ObtenerNegocioId(HttpContext http, CancellationToken ct) =>
        Task.FromResult(http.ObtenerUsuarioActual()?.NegocioId);
}

public static class UsuarioActualExtensiones
{
    private const string Clave = "Panel.UsuarioActual";

    public static UsuarioActual? ObtenerUsuarioActual(this HttpContext http) =>
        http.Items.TryGetValue(Clave, out var u) ? u as UsuarioActual : null;

    internal static void GuardarUsuarioActual(this HttpContext http, UsuarioActual usuario) => http.Items[Clave] = usuario;
}

/// <summary>
/// En <c>/api</c>, si el token es válido busca el staff con ese <c>sub</c>. Si no existe (o su negocio está inactivo)
/// responde 403. Sin token no hace nada: cada endpoint responde 401.
/// </summary>
public class UsuarioActualMiddleware(RequestDelegate siguiente)
{
    public async Task InvokeAsync(HttpContext http, AppDbContext db)
    {
        if (http.Request.Path.StartsWithSegments("/api") && http.User.Identity?.IsAuthenticated == true)
        {
            var sub = http.User.FindFirst("sub")?.Value;
            UsuarioActual? usuario = null;
            if (Guid.TryParse(sub, out var usuarioId))
            {
                usuario = await db.Staff.AsNoTracking()
                    .Where(s => s.UsuarioId == usuarioId && s.Negocio!.Activo)
                    .Select(s => new UsuarioActual(usuarioId, s.Id, s.Nombre, s.Rol, s.NegocioId, s.Negocio!.Nombre, s.Negocio.Tipo))
                    .SingleOrDefaultAsync(http.RequestAborted);
            }

            if (usuario is null)
            {
                http.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            http.GuardarUsuarioActual(usuario);
        }
        await siguiente(http);
    }
}

public static class EndpointsPanel
{
    public static void MapEndpointsPanel(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/yo", (HttpContext http) =>
        {
            var u = http.ObtenerUsuarioActual();
            return u is null
                ? Results.Unauthorized()
                : Results.Ok(new
                {
                    usuario = new { id = u.UsuarioId, nombre = u.Nombre },
                    rol = u.Rol,
                    negocio = new { id = u.NegocioId, nombre = u.NegocioNombre, tipo = u.Tipo }
                });
        });

        // Pedidos de turno (A3). El negocio y quien resuelve salen del usuario actual.
        api.MapGet("/solicitudes", (HttpContext http, PedidosTurno pedidos, string? estado, CancellationToken ct) =>
            ConUsuario(http, u => pedidos.Listar(u, estado, ct)));
        api.MapPost("/solicitudes/{id:guid}/confirmar", (HttpContext http, PedidosTurno pedidos, Guid id, ResolverPedido? cuerpo, CancellationToken ct) =>
            ConUsuario(http, u => pedidos.Confirmar(u, id, cuerpo, ct)));
        api.MapPost("/solicitudes/{id:guid}/rechazar", (HttpContext http, PedidosTurno pedidos, Guid id, ResolverPedido? cuerpo, CancellationToken ct) =>
            ConUsuario(http, u => pedidos.Rechazar(u, id, cuerpo, ct)));

        // Conversaciones (A4).
        api.MapGet("/conversaciones", (HttpContext http, Conversaciones c, CancellationToken ct) =>
            ConUsuario(http, u => c.Listar(u, ct)));
        api.MapGet("/conversaciones/{contactoId:guid}", (HttpContext http, Conversaciones c, Guid contactoId, CancellationToken ct) =>
            ConUsuario(http, u => c.Detalle(u, contactoId, ct)));
        api.MapPost("/conversaciones/{contactoId:guid}/responder", (HttpContext http, Conversaciones c, Guid contactoId, ResponderConversacion? cuerpo, CancellationToken ct) =>
            ConUsuario(http, u => c.Responder(u, contactoId, cuerpo, ct)));
        api.MapPost("/conversaciones/{contactoId:guid}/devolver-al-asistente", (HttpContext http, Conversaciones c, Guid contactoId, CancellationToken ct) =>
            ConUsuario(http, u => c.DevolverAlAsistente(u, contactoId, ct)));

        // Inicio (A2), negocio y equipo (A9), contactos e importación CSV (A6).
        api.MapGet("/inicio", (HttpContext http, Inicio inicio, CancellationToken ct) =>
            ConUsuario(http, u => inicio.Ver(u, ct)));
        api.MapGet("/negocio", (HttpContext http, MiNegocio n, CancellationToken ct) =>
            ConUsuario(http, u => n.Ver(u, ct)));
        api.MapPut("/negocio/info", (HttpContext http, MiNegocio n, System.Text.Json.JsonElement info, CancellationToken ct) =>
            ConUsuario(http, u => n.EditarInfo(u, info, ct)));   // solo dueño: lo controla EditarInfo con EsDueno
        api.MapGet("/staff", (HttpContext http, MiNegocio n, CancellationToken ct) =>
            ConUsuario(http, u => n.Equipo(u, ct)));
        api.MapGet("/contactos", (HttpContext http, ContactosPanel c, CancellationToken ct) =>
            ConUsuario(http, u => c.Listar(u, ct)));
        api.MapPost("/contactos/importar", (HttpContext http, ContactosPanel c, CancellationToken ct) =>
            ConUsuario(http, u => c.Importar(u, http.Request, ct)));
    }

    private static Task<IResult> ConUsuario(HttpContext http, Func<UsuarioActual, Task<IResult>> accion)
    {
        var usuario = http.ObtenerUsuarioActual();
        return usuario is null ? Task.FromResult(Results.Unauthorized()) : accion(usuario);
    }
}
