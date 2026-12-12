using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Asistente.Api.Nucleo.WhatsApp;
using Asistente.Api.Panel;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Taller;

public record CrearVehiculo(string? Patente, string? Telefono, string? Nombre, string? Marca, string? Modelo, int? Anio, int? Km,
    DateOnly? UltimoService, int? IntervaloMeses);

public record CambiarEstado(string? Estado);

public record RegistrarService(DateOnly? Fecha, int? Km);

/// <summary>
/// Vehículos y órdenes de taller en el panel (T2). Todo se limita al negocio del usuario actual; un vehículo de otro
/// negocio responde 404. El cambio de estado es un UPDATE condicional sobre la orden abierta (el índice único
/// <c>una_orden_abierta</c> evita dos órdenes abiertas por vehículo) y queda aunque el aviso al cliente falle.
/// El panel nunca da consentimiento: los contactos que se crean acá quedan con <c>acepta_avisos = false</c>.
/// </summary>
public partial class Vehiculos(AppDbContext db, ClienteWhatsApp whatsApp, TimeProvider reloj, ILogger<Vehiculos> log)
{
    public const string PlantillaEstadoVehiculo = "estado_vehiculo";
    public const int MaxListado = 100;

    private static readonly string[] Estados = ["recibido", "en_diagnostico", "esperando_repuesto", "en_reparacion", "listo", "entregado"];

    public static readonly IReadOnlyDictionary<string, string> EstadoEnPalabras = new Dictionary<string, string>()
    {
        ["recibido"] = "lo recibimos en el taller",
        ["en_diagnostico"] = "está en diagnóstico",
        ["esperando_repuesto"] = "está esperando un repuesto",
        ["en_reparacion"] = "está en reparación",
        ["listo"] = "está listo para retirar"
    };

    [GeneratedRegex("^[A-Z0-9]{5,8}$")]
    private static partial Regex PatenteValida();

    public async Task<IResult> Listar(UsuarioActual usuario, string? buscar, CancellationToken ct)
    {
        var consulta = db.Vehiculos.AsNoTracking().Where(v => v.NegocioId == usuario.NegocioId);

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var texto = buscar.Trim();
            var patente = NormalizarPatente(texto);
            var patron = $"%{texto.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            var patronPatente = $"%{patente}%";
            consulta = consulta.Where(v =>
                (patente.Length > 0 && EF.Functions.Like(v.Patente, patronPatente)) ||
                EF.Functions.ILike(v.Contacto!.Nombre ?? "", patron) ||
                EF.Functions.Like(v.Contacto!.Telefono, patron));
        }

        var filas = await consulta.OrderBy(v => v.Patente).Take(MaxListado)
            .Select(v => new
            {
                v.Id, v.Patente, v.Marca, v.Modelo, v.Anio, v.Km, v.UltimoService, v.IntervaloMeses,
                Cliente = new { Id = v.ContactoId, v.Contacto!.Nombre, v.Contacto.Telefono },
                Orden = db.Ordenes.Where(o => o.VehiculoId == v.Id && o.Abierta)
                    .Select(o => new { o.Id, o.Estado, o.AvisadoEn, o.CreadoEn, o.ActualizadoEn })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);
        return Results.Ok(filas);
    }

    public async Task<IResult> Crear(UsuarioActual usuario, CrearVehiculo? pedido, CancellationToken ct)
    {
        if (pedido is null) return Error(400, "Mandá los datos del vehículo.");

        var patente = NormalizarPatente(pedido.Patente);
        if (!PatenteValida().IsMatch(patente)) return Error(400, "La patente no es válida (solo letras y números, de 5 a 8 caracteres).");

        var telefono = ContactosPanel.NormalizarTelefono(pedido.Telefono);
        if (telefono is null) return Error(400, "El teléfono es inválido (usá el formato con código de país, por ejemplo 5491112345678).");

        var nombre = Limpiar(pedido.Nombre);
        var marca = Limpiar(pedido.Marca);
        var modelo = Limpiar(pedido.Modelo);
        if (nombre is { Length: > ContactosPanel.MaxLargoNombre }) return Error(400, $"El nombre no puede pasar de {ContactosPanel.MaxLargoNombre} caracteres.");
        if (marca is { Length: > 50 } || modelo is { Length: > 50 }) return Error(400, "La marca y el modelo no pueden pasar de 50 caracteres.");

        var hoy = HoyLocal(usuario);
        if (pedido.Anio is { } anio && (anio < 1950 || anio > hoy.Year + 1)) return Error(400, "El año no es válido.");
        if (pedido.Km is < 0) return Error(400, "El kilometraje no puede ser negativo.");
        if (pedido.UltimoService is { } us && us > hoy) return Error(400, "La fecha del último service no puede ser futura.");

        var negocio = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == usuario.NegocioId, ct);
        var intervalo = pedido.IntervaloMeses ?? IntervaloPorDefecto(negocio);
        if (intervalo is < 1 or > 60) return Error(400, "El intervalo de service tiene que ir de 1 a 60 meses.");

        if (await db.Vehiculos.AnyAsync(v => v.NegocioId == usuario.NegocioId && v.Patente == patente, ct))
            return Error(409, "Ya hay un vehículo con esa patente.");

        // El cliente se busca por teléfono; si no existe se crea sin consentimiento (el aviso lo acepta él por WhatsApp).
        var contacto = await db.Contactos.SingleOrDefaultAsync(c => c.NegocioId == usuario.NegocioId && c.Telefono == telefono, ct);
        var contactoNuevo = contacto is null;
        if (contacto is null)
        {
            contacto = new Contacto
            {
                Id = Guid.NewGuid(), NegocioId = usuario.NegocioId, Telefono = telefono, Nombre = nombre,
                CreadoEn = reloj.GetUtcNow().UtcDateTime
            };
            db.Contactos.Add(contacto);
        }

        var vehiculo = new Vehiculo
        {
            Id = Guid.NewGuid(), NegocioId = usuario.NegocioId, ContactoId = contacto.Id, Patente = patente,
            Marca = marca, Modelo = modelo, Anio = (short?)pedido.Anio, Km = pedido.Km, UltimoService = pedido.UltimoService,
            IntervaloMeses = (short)intervalo
        };
        db.Vehiculos.Add(vehiculo);

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            return Error(409, "Alguien cargó la misma patente o el mismo cliente al mismo tiempo. Probá de nuevo.");
        }

        log.LogInformation("Vehículo creado en el negocio {NegocioId}; cliente nuevo: {ClienteNuevo}", usuario.NegocioId, contactoNuevo);
        return Results.Json(new { id = vehiculo.Id, patente, contactoId = contacto.Id, contactoNuevo }, statusCode: 201);
    }

    public async Task<IResult> CambiarEstado(UsuarioActual usuario, Guid id, CambiarEstado? pedido, CancellationToken ct)
    {
        var estado = pedido?.Estado?.Trim();
        if (estado is null || !Estados.Contains(estado))
            return Error(400, "El estado tiene que ser recibido, en_diagnostico, esperando_repuesto, en_reparacion, listo o entregado.");

        var vehiculo = await db.Vehiculos.AsNoTracking().Include(v => v.Contacto)
            .SingleOrDefaultAsync(v => v.Id == id && v.NegocioId == usuario.NegocioId, ct);
        if (vehiculo is null) return Results.NotFound();

        var ahora = reloj.GetUtcNow().UtcDateTime;
        var cierra = estado == "entregado";

        // UPDATE condicional sobre la orden abierta: solo si el estado cambia. avisado_en se borra porque el estado nuevo no se avisó todavía.
        var afectadas = await ActualizarOrdenAbierta(id, estado, cierra, ahora, ct);
        if (afectadas == 0)
        {
            var actual = await db.Ordenes.AsNoTracking().Where(o => o.VehiculoId == id && o.Abierta).Select(o => o.Estado).SingleOrDefaultAsync(ct);
            if (actual == estado) return Results.Ok(new { vehiculoId = id, estado, cambio = false, avisado = false });

            if (actual is null)
            {
                if (cierra) return Error(409, "El vehículo no tiene una orden abierta para entregar.");
                db.Ordenes.Add(new Orden { Id = Guid.NewGuid(), NegocioId = usuario.NegocioId, VehiculoId = id, Estado = estado, CreadoEn = ahora, ActualizadoEn = ahora });
                try { await db.SaveChangesAsync(ct); }
                catch (DbUpdateException)
                {
                    // Otra persona abrió la orden justo ahora: se actualiza esa.
                    db.ChangeTracker.Clear();
                    if (await ActualizarOrdenAbierta(id, estado, cierra, ahora, ct) == 0)
                        return Error(409, "Alguien cambió el estado al mismo tiempo. Probá de nuevo.");
                }
            }
        }

        var orden = await db.Ordenes.AsNoTracking().OrderByDescending(o => o.ActualizadoEn).FirstAsync(o => o.VehiculoId == id, ct);
        var avisado = !cierra && await Avisar(usuario, vehiculo, estado, orden.Id, ahora, ct);

        log.LogInformation("Vehículo del negocio {NegocioId} pasó a {Estado}; cliente avisado: {Avisado}", usuario.NegocioId, estado, avisado);
        return Results.Ok(new
        {
            vehiculoId = id, estado, cambio = true, abierta = orden.Abierta, ordenId = orden.Id, avisado,
            avisadoEn = avisado ? ahora : (DateTime?)null
        });
    }

    public async Task<IResult> RegistrarService(UsuarioActual usuario, Guid id, RegistrarService? pedido, CancellationToken ct)
    {
        var hoy = HoyLocal(usuario);
        var fecha = pedido?.Fecha ?? hoy;
        if (fecha > hoy) return Error(400, "La fecha del service no puede ser futura.");
        if (pedido?.Km is < 0) return Error(400, "El kilometraje no puede ser negativo.");
        var km = pedido?.Km;

        var afectadas = await db.Vehiculos.Where(v => v.Id == id && v.NegocioId == usuario.NegocioId)
            .ExecuteUpdateAsync(v => v
                .SetProperty(x => x.UltimoService, fecha)
                .SetProperty(x => x.Km, x => km ?? x.Km), ct);
        if (afectadas == 0) return Results.NotFound();

        log.LogInformation("Service registrado en el negocio {NegocioId}", usuario.NegocioId);
        return Results.Ok(new { id, ultimoService = fecha, km });
    }

    private Task<int> ActualizarOrdenAbierta(Guid vehiculoId, string estado, bool cierra, DateTime ahora, CancellationToken ct) =>
        db.Ordenes.Where(o => o.VehiculoId == vehiculoId && o.Abierta && o.Estado != estado)
            .ExecuteUpdateAsync(o => o
                .SetProperty(x => x.Estado, estado)
                .SetProperty(x => x.Abierta, !cierra)
                .SetProperty(x => x.AvisadoEn, (DateTime?)null)
                .SetProperty(x => x.ActualizadoEn, ahora), ct);

    /// <summary>
    /// Avisa al cliente: dentro de 24 h por texto; fuera, por la plantilla <c>estado_vehiculo</c> (solo si aceptó avisos).
    /// Si no se puede, el estado queda cambiado igual y devuelve <c>false</c>; si se puede, marca <c>avisado_en</c>.
    /// </summary>
    private async Task<bool> Avisar(UsuarioActual usuario, Vehiculo vehiculo, string estado, Guid ordenId, DateTime ahora, CancellationToken ct)
    {
        var palabras = EstadoEnPalabras[estado];
        var descripcion = string.Join(' ', new[] { vehiculo.Marca, vehiculo.Modelo }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } d
            ? $"{d} ({vehiculo.Patente})"
            : vehiculo.Patente;
        try
        {
            var negocio = await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == usuario.NegocioId, ct);
            var telefono = vehiculo.Contacto!.Telefono;
            bool enviado;
            if (await whatsApp.DentroDeVentana24h(negocio, telefono, ct))
            {
                await whatsApp.EnviarTexto(negocio, telefono, $"Hola. Tu {descripcion} {palabras}.", ct: ct);
                enviado = true;
            }
            else
            {
                enviado = await whatsApp.EnviarPlantilla(negocio, telefono, PlantillaEstadoVehiculo, [descripcion, palabras], ct: ct) is not null;
            }

            if (enviado)
                await db.Ordenes.Where(o => o.Id == ordenId).ExecuteUpdateAsync(o => o.SetProperty(x => x.AvisadoEn, ahora), ct);
            return enviado;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("No se pudo avisar el estado del vehículo en el negocio {NegocioId}: {Error}", usuario.NegocioId, ex.GetType().Name);
            return false;
        }
    }

    /// <summary>Mayúsculas y sin espacios, guiones ni puntos.</summary>
    public static string NormalizarPatente(string? texto) =>
        string.Concat((texto ?? "").Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '.')).ToUpperInvariant();

    private static string? Limpiar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static int IntervaloPorDefecto(Negocio negocio)
    {
        try
        {
            using var doc = JsonDocument.Parse(negocio.Config);
            if (doc.RootElement.TryGetProperty("intervalo_service_meses_default", out var v) && v.TryGetInt32(out var n) && n is >= 1 and <= 60)
                return n;
        }
        catch (JsonException) { }
        return 6;
    }

    private DateOnly HoyLocal(UsuarioActual usuario)
    {
        var utc = reloj.GetUtcNow();
        try
        {
            var zona = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, zona).DateTime);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return DateOnly.FromDateTime(utc.UtcDateTime);
        }
    }

    private static IResult Error(int estado, string mensaje) => Results.Json(new { error = mensaje }, statusCode: estado);
}
