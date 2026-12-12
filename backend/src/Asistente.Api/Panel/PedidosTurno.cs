using System.Globalization;
using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Panel;

public record ResolverPedido(string? Mensaje);

/// <summary>
/// Pedidos de turno en el panel (A3): listar, confirmar y rechazar. Todo se limita al negocio del usuario actual.
/// Resolver es un único UPDATE condicional (<c>estado = 'pendiente'</c>): si dos personas lo intentan a la vez, gana
/// la primera y la otra recibe 409 con el nombre de quien lo resolvió.
/// </summary>
public class PedidosTurno(AppDbContext db, ClienteWhatsApp whatsApp, TimeProvider reloj, ILogger<PedidosTurno> log)
{
    public const string PlantillaSolicitudActualizada = "solicitud_actualizada";
    public const int MaxLargoMensaje = 500;
    public const int MaxListado = 100;

    private static readonly string[] Estados = ["pendiente", "confirmada", "rechazada", "cancelada"];
    private static readonly CultureInfo Es = new("es-AR");

    public async Task<IResult> Listar(UsuarioActual usuario, string? estado, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(estado) && !Estados.Contains(estado))
            return Error(400, "El estado tiene que ser pendiente, confirmada, rechazada o cancelada.");

        var consulta = db.Solicitudes.AsNoTracking().Where(s => s.NegocioId == usuario.NegocioId);
        if (!string.IsNullOrWhiteSpace(estado)) consulta = consulta.Where(s => s.Estado == estado);

        // Los pendientes, del más viejo al más nuevo (se atienden por orden); el resto, del más reciente.
        var filas = await (estado == "pendiente" ? consulta.OrderBy(s => s.CreadoEn) : consulta.OrderByDescending(s => s.CreadoEn))
            .Take(MaxListado)
            .Select(s => new
            {
                s.Id, s.Numero, s.Fecha, s.Hora, s.Detalle, s.Estado, s.RespuestaStaff, s.CreadoEn, s.ResueltoEn,
                Contacto = new { Id = s.ContactoId, Nombre = s.Contacto!.Nombre, Telefono = s.Contacto.Telefono },
                ResueltaPor = db.Staff.Where(x => x.Id == s.ResueltaPor).Select(x => x.Nombre).FirstOrDefault()
            })
            .ToListAsync(ct);

        return Results.Ok(filas.Select(f => new
        {
            f.Id, f.Numero, f.Fecha, f.Hora, Detalle = LeerDetalle(f.Detalle), f.Estado, f.RespuestaStaff,
            f.ResueltaPor, f.CreadoEn, f.ResueltoEn, f.Contacto
        }));
    }

    public Task<IResult> Confirmar(UsuarioActual usuario, Guid id, ResolverPedido? pedido, CancellationToken ct) =>
        Resolver(usuario, id, "confirmada", pedido, ct);

    public Task<IResult> Rechazar(UsuarioActual usuario, Guid id, ResolverPedido? pedido, CancellationToken ct) =>
        Resolver(usuario, id, "rechazada", pedido, ct);

    private async Task<IResult> Resolver(UsuarioActual usuario, Guid id, string nuevoEstado, ResolverPedido? pedido, CancellationToken ct)
    {
        var mensaje = string.IsNullOrWhiteSpace(pedido?.Mensaje) ? null : pedido.Mensaje.Trim();
        if (mensaje is { Length: > MaxLargoMensaje })
            return Error(400, $"El mensaje no puede pasar de {MaxLargoMensaje} caracteres.");

        var ahora = reloj.GetUtcNow().UtcDateTime;
        var afectadas = await db.Solicitudes
            .Where(s => s.Id == id && s.NegocioId == usuario.NegocioId && s.Estado == "pendiente")
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Estado, nuevoEstado)
                .SetProperty(x => x.RespuestaStaff, mensaje)
                .SetProperty(x => x.ResueltaPor, usuario.StaffId)
                .SetProperty(x => x.ResueltoEn, ahora), ct);

        if (afectadas == 0)
        {
            // O no existe en este negocio (404), o ya la resolvió otra persona (409).
            var actual = await db.Solicitudes.AsNoTracking()
                .Where(s => s.Id == id && s.NegocioId == usuario.NegocioId)
                .Select(s => new { s.Estado, ResueltaPor = db.Staff.Where(x => x.Id == s.ResueltaPor).Select(x => x.Nombre).FirstOrDefault() })
                .SingleOrDefaultAsync(ct);
            if (actual is null) return Results.NotFound();

            var quien = actual.ResueltaPor is null ? "" : $" Ya lo resolvió {actual.ResueltaPor}.";
            return Results.Json(
                new { error = $"El pedido ya no está pendiente (está {actual.Estado}).{quien}", estado = actual.Estado, resueltaPor = actual.ResueltaPor },
                statusCode: 409);
        }

        var solicitud = await db.Solicitudes.AsNoTracking().Include(s => s.Contacto).SingleAsync(s => s.Id == id, ct);
        var avisado = await Avisar(usuario, solicitud, mensaje, ct);
        log.LogInformation("Pedido {Numero} del negocio {NegocioId} {Estado}; cliente avisado: {Avisado}", solicitud.Numero, usuario.NegocioId, nuevoEstado, avisado);
        return Results.Ok(new { id = solicitud.Id, numero = solicitud.Numero, estado = solicitud.Estado, resueltaPor = usuario.Nombre, avisado });
    }

    /// <summary>
    /// Avisa al cliente. Dentro de la ventana de 24 h va como texto (con el mensaje del staff); fuera, como plantilla
    /// (solo si aceptó avisos). Si no se puede, el pedido queda resuelto igual y se devuelve <c>false</c>.
    /// </summary>
    private async Task<bool> Avisar(UsuarioActual usuario, Solicitud solicitud, string? mensaje, CancellationToken ct)
    {
        var negocio = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == usuario.NegocioId, ct);
        var telefono = solicitud.Contacto!.Telefono;
        var resultado = solicitud.Estado == "confirmada" ? "confirmado" : "rechazado";
        var cuando = solicitud.Fecha is { } f && solicitud.Hora is { } h
            ? $"{f.ToString("dddd dd/MM", Es)} {h:HH:mm}"
            : "sin fecha";

        try
        {
            if (await whatsApp.DentroDeVentana24h(negocio, telefono, ct))
            {
                var texto = $"Tu pedido de turno ({cuando}) fue {resultado}." + (mensaje is null ? "" : $" {mensaje}");
                await whatsApp.EnviarTexto(negocio, telefono, texto, ct: ct);
                return true;
            }

            var id = await whatsApp.EnviarPlantilla(negocio, telefono, PlantillaSolicitudActualizada,
                [resultado, cuando, mensaje ?? "Gracias por escribirnos."], ct: ct);
            return id is not null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("No se pudo avisar al cliente del pedido {Numero}: {Error}", solicitud.Numero, ex.GetType().Name);
            return false;
        }
    }

    private static object LeerDetalle(string detalle)
    {
        try { return JsonSerializer.Deserialize<JsonElement>(detalle); }
        catch (JsonException) { return new { }; }
    }

    private static IResult Error(int estado, string mensaje) => Results.Json(new { error = mensaje }, statusCode: estado);
}
