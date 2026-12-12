using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Panel;

public record ResponderConversacion(string? Texto);

/// <summary>
/// Conversaciones en el panel (A4): lista, detalle, responder y devolver al asistente. Todo se limita al negocio del
/// usuario actual; un contacto de otro negocio es 404. Una conversación está "derivada" mientras
/// <c>contactos.pausado_hasta</c> sea futuro (el router no deja contestar al bot).
/// </summary>
public class Conversaciones(AppDbContext db, ClienteWhatsApp whatsApp, TimeProvider reloj, ILogger<Conversaciones> log)
{
    public const int MaxLargoTexto = 4000;
    public const int MaxListado = 100;
    public const int MaxMensajes = 200;

    public async Task<IResult> Listar(UsuarioActual usuario, CancellationToken ct)
    {
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var desde24h = ahora.AddHours(-24);

        var filas = await db.Contactos.AsNoTracking()
            .Where(c => c.NegocioId == usuario.NegocioId
                && db.Mensajes.Any(m => m.NegocioId == c.NegocioId && m.Telefono == c.Telefono))
            .Select(c => new
            {
                c.Id, c.Nombre, c.Telefono, c.PausadoHasta,
                Ultimo = db.Mensajes.Where(m => m.NegocioId == c.NegocioId && m.Telefono == c.Telefono)
                    .OrderByDescending(m => m.CreadoEn)
                    .Select(m => new { m.Rol, m.Tipo, m.Contenido, m.CreadoEn }).First(),
                UltimoCliente = db.Mensajes.Where(m => m.NegocioId == c.NegocioId && m.Telefono == c.Telefono && m.Rol == "cliente")
                    .Max(m => (DateTime?)m.CreadoEn),
                UltimaPersona = db.Mensajes.Where(m => m.NegocioId == c.NegocioId && m.Telefono == c.Telefono && m.Rol == "persona")
                    .Max(m => (DateTime?)m.CreadoEn)
            })
            .ToListAsync(ct);

        var conversaciones = filas.Select(f =>
        {
            var derivada = f.PausadoHasta is { } p && p > ahora;
            return new
            {
                f.Id, f.Nombre, f.Telefono,
                Derivada = derivada,
                SinResponder = derivada && (f.UltimaPersona is null || f.UltimaPersona < f.UltimoCliente),
                DentroDeVentana24h = f.UltimoCliente >= desde24h,
                UltimoMensaje = new { f.Ultimo.Rol, f.Ultimo.Tipo, Texto = TextoDe(f.Ultimo.Contenido), f.Ultimo.CreadoEn }
            };
        });

        // Primero las derivadas sin responder, después las más recientes.
        return Results.Ok(conversaciones
            .OrderByDescending(c => c.SinResponder)
            .ThenByDescending(c => c.UltimoMensaje.CreadoEn)
            .Take(MaxListado));
    }

    public async Task<IResult> Detalle(UsuarioActual usuario, Guid contactoId, CancellationToken ct)
    {
        var contacto = await Buscar(usuario, contactoId, ct);
        if (contacto is null) return Results.NotFound();

        var ahora = reloj.GetUtcNow().UtcDateTime;
        var mensajes = await db.Mensajes.AsNoTracking()
            .Where(m => m.NegocioId == usuario.NegocioId && m.Telefono == contacto.Telefono)
            .OrderByDescending(m => m.CreadoEn).Take(MaxMensajes)
            .Select(m => new { m.Id, m.Rol, m.Tipo, m.Contenido, m.CreadoEn })
            .ToListAsync(ct);
        mensajes.Reverse();

        var negocio = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == usuario.NegocioId, ct);
        return Results.Ok(new
        {
            contacto = new { contacto.Id, contacto.Nombre, contacto.Telefono },
            derivada = contacto.PausadoHasta is { } p && p > ahora,
            dentroDeVentana24h = await whatsApp.DentroDeVentana24h(negocio, contacto.Telefono, ct),
            mensajes = mensajes.Select(m => new { m.Id, m.Rol, m.Tipo, Texto = TextoDe(m.Contenido), m.CreadoEn })
        });
    }

    /// <summary>
    /// Responde como persona, por WhatsApp (texto). Fuera de la ventana de 24 h responde 422: no se manda plantilla,
    /// el cliente tiene que volver a escribir.
    /// </summary>
    public async Task<IResult> Responder(UsuarioActual usuario, Guid contactoId, ResponderConversacion? cuerpo, CancellationToken ct)
    {
        var texto = cuerpo?.Texto?.Trim();
        if (string.IsNullOrEmpty(texto)) return Error(400, "Escribí el mensaje.");
        if (texto.Length > MaxLargoTexto) return Error(400, $"El mensaje no puede pasar de {MaxLargoTexto} caracteres.");

        var contacto = await Buscar(usuario, contactoId, ct);
        if (contacto is null) return Results.NotFound();

        var negocio = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == usuario.NegocioId, ct);
        if (!await whatsApp.DentroDeVentana24h(negocio, contacto.Telefono, ct))
            return Error(422, "Pasaron más de 24 horas desde el último mensaje del cliente. No se puede responder por WhatsApp hasta que vuelva a escribir.");

        try
        {
            await whatsApp.EnviarTexto(negocio, contacto.Telefono, texto, rol: "persona", ct: ct);
        }
        catch (VentanaCerradaException)
        {
            return Error(422, "Pasaron más de 24 horas desde el último mensaje del cliente. No se puede responder por WhatsApp hasta que vuelva a escribir.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("No se pudo enviar la respuesta del panel (negocio {NegocioId}): {Error}", usuario.NegocioId, ex.GetType().Name);
            return Error(502, "No se pudo enviar el mensaje por WhatsApp. Probá de nuevo en un momento.");
        }

        log.LogInformation("Respuesta de {Staff} enviada en el negocio {NegocioId}", usuario.StaffId, usuario.NegocioId);
        return Results.Ok(new { enviado = true });
    }

    public async Task<IResult> DevolverAlAsistente(UsuarioActual usuario, Guid contactoId, CancellationToken ct)
    {
        var afectadas = await db.Contactos
            .Where(c => c.Id == contactoId && c.NegocioId == usuario.NegocioId)
            .ExecuteUpdateAsync(c => c.SetProperty(x => x.PausadoHasta, (DateTime?)null), ct);
        if (afectadas == 0) return Results.NotFound();

        log.LogInformation("Conversación devuelta al asistente en el negocio {NegocioId}", usuario.NegocioId);
        return Results.Ok(new { derivada = false });
    }

    private Task<Nucleo.Contacto?> Buscar(UsuarioActual usuario, Guid contactoId, CancellationToken ct) =>
        db.Contactos.AsNoTracking().SingleOrDefaultAsync(c => c.Id == contactoId && c.NegocioId == usuario.NegocioId, ct);

    /// <summary>Texto legible del mensaje: el campo "texto"; para plantillas, su nombre; si no hay, null.</summary>
    private static string? TextoDe(string contenido)
    {
        try
        {
            using var doc = JsonDocument.Parse(contenido);
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object) return null;
            if (raiz.TryGetProperty("texto", out var t) && t.ValueKind == JsonValueKind.String) return t.GetString();
            if (raiz.TryGetProperty("plantilla", out var p) && p.ValueKind == JsonValueKind.String) return $"[Plantilla {p.GetString()}]";
            return null;
        }
        catch (JsonException) { return null; }
    }

    private static IResult Error(int estado, string mensaje) => Results.Json(new { error = mensaje }, statusCode: estado);
}
