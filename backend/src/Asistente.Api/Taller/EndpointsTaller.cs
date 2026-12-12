using Asistente.Api.Panel;

namespace Asistente.Api.Taller;

public static class EndpointsTaller
{
    /// <summary>
    /// Endpoints de taller para el panel. El negocio sale siempre del usuario actual, nunca de la URL ni del body.
    /// Un usuario de un negocio que no es taller recibe 403.
    /// </summary>
    public static void MapEndpointsTaller(this WebApplication app)
    {
        var grupo = app.MapGroup("/api/taller/vehiculos");

        grupo.MapGet("", (HttpContext http, Vehiculos v, string? buscar, CancellationToken ct) =>
            ConUsuarioTaller(http, u => v.Listar(u, buscar, ct)));
        grupo.MapPost("", (HttpContext http, Vehiculos v, CrearVehiculo? cuerpo, CancellationToken ct) =>
            ConUsuarioTaller(http, u => v.Crear(u, cuerpo, ct)));
        grupo.MapPost("/importar", (HttpContext http, Vehiculos v, CancellationToken ct) =>
            ConUsuarioTaller(http, u => v.Importar(u, http.Request, ct)));
        grupo.MapPut("/{id:guid}/estado", (HttpContext http, Vehiculos v, Guid id, CambiarEstado? cuerpo, CancellationToken ct) =>
            ConUsuarioTaller(http, u => v.CambiarEstado(u, id, cuerpo, ct)));
        grupo.MapPost("/{id:guid}/service", (HttpContext http, Vehiculos v, Guid id, RegistrarService? cuerpo, CancellationToken ct) =>
            ConUsuarioTaller(http, u => v.RegistrarService(u, id, cuerpo, ct)));

        var diagnosticos = app.MapGroup("/api/taller/diagnosticos");

        diagnosticos.MapGet("", (HttpContext http, Diagnosticos d, CancellationToken ct) =>
            ConUsuarioTaller(http, u => d.Listar(u, ct)));
        diagnosticos.MapPut("/{id:guid}/correccion", (HttpContext http, Diagnosticos d, Guid id, GuardarCorreccion? cuerpo, CancellationToken ct) =>
            ConUsuarioTaller(http, u => d.GuardarCorreccion(u, id, cuerpo, ct)));
    }

    private static Task<IResult> ConUsuarioTaller(HttpContext http, Func<UsuarioActual, Task<IResult>> accion)
    {
        var usuario = http.ObtenerUsuarioActual();
        if (usuario is null) return Task.FromResult(Results.Unauthorized());
        if (usuario.Tipo != "taller") return Task.FromResult(Results.Forbid());
        return accion(usuario);
    }
}
