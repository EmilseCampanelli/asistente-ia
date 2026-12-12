using System.Text.Json;
using Asistente.Api.Datos;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Panel;

/// <summary>
/// Mi negocio (A9): ver y editar <c>negocios.info</c> (solo dueño) y ver quiénes reciben alertas. El asistente lee
/// <c>info</c> de la base en cada respuesta, así que un cambio vale desde la siguiente.
/// </summary>
public class MiNegocio(AppDbContext db, ILogger<MiNegocio> log)
{
    public const int MaxLargoInfo = 20_000;

    public async Task<IResult> Ver(UsuarioActual usuario, CancellationToken ct)
    {
        var n = await db.Negocios.AsNoTracking().SingleAsync(x => x.Id == usuario.NegocioId, ct);
        return Results.Ok(new { n.Id, n.Nombre, n.Tipo, n.ZonaHoraria, Info = LeerInfo(n.Info) });
    }

    public async Task<IResult> EditarInfo(UsuarioActual usuario, JsonElement info, CancellationToken ct)
    {
        if (!usuario.EsDueno) return Results.Json(new { error = "Solo el dueño puede editar la información del negocio." }, statusCode: 403);
        if (info.ValueKind != JsonValueKind.Object) return Results.BadRequest(new { error = "La información tiene que ser un objeto JSON." });

        var texto = info.GetRawText();
        if (texto.Length > MaxLargoInfo) return Results.BadRequest(new { error = $"La información no puede pasar de {MaxLargoInfo} caracteres." });

        await db.Negocios.Where(n => n.Id == usuario.NegocioId).ExecuteUpdateAsync(n => n.SetProperty(x => x.Info, texto), ct);
        log.LogInformation("Información del negocio {NegocioId} actualizada por {Staff}", usuario.NegocioId, usuario.StaffId);
        return Results.Ok(new { info });
    }

    /// <summary>Quiénes reciben alertas por WhatsApp (y el resto del equipo).</summary>
    public async Task<IResult> Equipo(UsuarioActual usuario, CancellationToken ct) =>
        Results.Ok(await db.Staff.AsNoTracking()
            .Where(s => s.NegocioId == usuario.NegocioId)
            .OrderBy(s => s.Nombre)
            .Select(s => new { s.Id, s.Nombre, s.Telefono, s.Rol, s.RecibeAlertas })
            .ToListAsync(ct));

    private static JsonElement LeerInfo(string texto)
    {
        try { return JsonDocument.Parse(string.IsNullOrWhiteSpace(texto) ? "{}" : texto).RootElement.Clone(); }
        catch (JsonException) { return JsonDocument.Parse("{}").RootElement.Clone(); }
    }
}
