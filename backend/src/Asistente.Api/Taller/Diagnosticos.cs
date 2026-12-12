using System.Text.Json;
using Asistente.Api.Datos;
using Asistente.Api.Panel;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Taller;

public record GuardarCorreccion(string? Correccion);

/// <summary>
/// Diagnósticos iniciales en el panel (T3, spec 004 A8). Todo se limita al negocio del usuario actual; un diagnóstico de
/// otro negocio responde 404. La corrección del mecánico se guarda con un UPDATE condicional por id y negocio.
/// </summary>
public class Diagnosticos(AppDbContext db, ILogger<Diagnosticos> log)
{
    public const int MaxListado = 100;
    public const int MaxLargoCorreccion = 2000;

    public async Task<IResult> Listar(UsuarioActual usuario, CancellationToken ct)
    {
        var filas = await db.Diagnosticos.AsNoTracking()
            .Where(d => d.NegocioId == usuario.NegocioId)
            .OrderByDescending(d => d.CreadoEn)
            .Take(MaxListado)
            .Select(d => new
            {
                d.Id, d.Sintomas, d.CausasPosibles, d.Urgencia, d.Resumen, d.CorreccionMecanico, d.CreadoEn,
                Cliente = new { Id = d.ContactoId, d.Contacto!.Nombre, d.Contacto.Telefono },
                Vehiculo = d.VehiculoId == null ? null : new { Id = d.VehiculoId, d.Vehiculo!.Patente, d.Vehiculo.Marca, d.Vehiculo.Modelo }
            })
            .ToListAsync(ct);

        // causas_posibles se guarda como jsonb de texto; al panel le llega como lista.
        return Results.Ok(filas.Select(d => new
        {
            d.Id, d.Sintomas, causasPosibles = LeerCausas(d.CausasPosibles), d.Urgencia, d.Resumen,
            correccionMecanico = d.CorreccionMecanico, d.CreadoEn, d.Cliente, d.Vehiculo
        }));
    }

    public async Task<IResult> GuardarCorreccion(UsuarioActual usuario, Guid id, GuardarCorreccion? pedido, CancellationToken ct)
    {
        var texto = pedido?.Correccion?.Trim();
        if (string.IsNullOrEmpty(texto)) return Error(400, "Escribí qué encontró el mecánico.");
        if (texto.Length > MaxLargoCorreccion) return Error(400, $"La corrección no puede pasar de {MaxLargoCorreccion} caracteres.");

        var afectadas = await db.Diagnosticos.Where(d => d.Id == id && d.NegocioId == usuario.NegocioId)
            .ExecuteUpdateAsync(d => d.SetProperty(x => x.CorreccionMecanico, texto), ct);
        if (afectadas == 0) return Results.NotFound();

        log.LogInformation("Corrección del mecánico guardada en el negocio {NegocioId}", usuario.NegocioId);
        return Results.Ok(new { id, correccionMecanico = texto });
    }

    private static string[] LeerCausas(string json)
    {
        try { return JsonSerializer.Deserialize<string[]>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    private static IResult Error(int estado, string mensaje) => Results.Json(new { error = mensaje }, statusCode: estado);
}
