using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Panel;

/// <summary>
/// Contactos del negocio en el panel: lista e importación por CSV. Todo se limita al negocio del usuario actual.
/// La importación NUNCA marca <c>acepta_avisos</c>: el consentimiento solo lo da el cliente por WhatsApp. En pádel el CSV
/// tiene que declarar que el jugador aceptó (columna <c>acepta_avisos</c>) y las filas sin esa declaración se rechazan
/// y se informan; las demás se crean con <c>acepta_avisos = false</c> hasta que él lo confirme por WhatsApp. A los contactos que ya existen no se les cambia nada.
/// </summary>
public class ContactosPanel(AppDbContext db, ILogger<ContactosPanel> log)
{
    public const int MaxListado = 500;
    public const int MaxFilas = 1000;
    public const int MaxBytes = 512 * 1024;
    public const int MaxLargoNombre = 100;

    private static readonly string[] Si = ["si", "s", "true", "1", "x", "yes", "y"];

    public async Task<IResult> Listar(UsuarioActual usuario, CancellationToken ct)
    {
        var contactos = await db.Contactos.AsNoTracking()
            .Where(c => c.NegocioId == usuario.NegocioId)
            .OrderBy(c => c.Nombre).ThenBy(c => c.Telefono)
            .Take(MaxListado)
            .Select(c => new
            {
                c.Id, c.Nombre, c.Telefono, c.AceptaAvisos, c.AceptaAvisosEn, c.BajaEn,
                RecibeAvisos = c.AceptaAvisos && c.BajaEn == null
            })
            .ToListAsync(ct);
        return Results.Ok(contactos);
    }

    public async Task<IResult> Importar(UsuarioActual usuario, HttpRequest pedido, CancellationToken ct)
    {
        var texto = await LeerCuerpo(pedido, ct);
        if (texto is null) return Error(413, $"El archivo es demasiado grande (máximo {MaxBytes / 1024} KB).");

        var filas = LectorCsv.Leer(texto);
        if (filas.Count == 0) return Error(400, "El archivo está vacío. La primera fila tiene que tener los nombres de las columnas.");

        var esPadel = usuario.Tipo == "padel";
        var columnas = filas[0].Select(LectorCsv.NormalizarEncabezado).ToList();
        var iTelefono = columnas.IndexOf("telefono");
        var iNombre = columnas.IndexOf("nombre");
        var iAcepta = columnas.IndexOf("acepta_avisos");
        if (iTelefono < 0) return Error(400, "Falta la columna telefono.");
        if (esPadel && iAcepta < 0) return Error(400, "Falta la columna acepta_avisos (si el jugador aceptó recibir avisos).");
        if (filas.Count - 1 > MaxFilas) return Error(400, $"Hay más de {MaxFilas} filas. Dividí el archivo.");

        var rechazadas = new List<object>();
        var nuevos = new Dictionary<string, Contacto>();
        for (var i = 1; i < filas.Count; i++)
        {
            var fila = filas[i];
            var numeroFila = i + 1; // como se ve en una planilla: la 1 es el encabezado
            string? Celda(int indice) => indice >= 0 && indice < fila.Count ? fila[indice] : null;

            var telefono = NormalizarTelefono(Celda(iTelefono));
            if (telefono is null) { rechazadas.Add(new { fila = numeroFila, motivo = "Teléfono inválido (usá el formato con código de país, por ejemplo 5491112345678)." }); continue; }

            if (esPadel && !Si.Contains(LectorCsv.NormalizarEncabezado(Celda(iAcepta) ?? "")))
            { rechazadas.Add(new { fila = numeroFila, motivo = "Sin consentimiento: acepta_avisos tiene que decir si." }); continue; }

            var nombre = string.IsNullOrWhiteSpace(Celda(iNombre)) ? null : Celda(iNombre)!.Trim();
            if (nombre is { Length: > MaxLargoNombre }) { rechazadas.Add(new { fila = numeroFila, motivo = $"El nombre pasa de {MaxLargoNombre} caracteres." }); continue; }

            if (nuevos.ContainsKey(telefono)) { rechazadas.Add(new { fila = numeroFila, motivo = "Teléfono repetido en el archivo." }); continue; }

            nuevos[telefono] = new Contacto { Id = Guid.NewGuid(), NegocioId = usuario.NegocioId, Telefono = telefono, Nombre = nombre };
        }

        // Los que ya existen en el negocio se dejan como están (nombre, consentimiento y baja incluidos).
        var telefonos = nuevos.Keys.ToList();
        var existentes = (await db.Contactos.AsNoTracking()
            .Where(c => c.NegocioId == usuario.NegocioId && telefonos.Contains(c.Telefono))
            .Select(c => c.Telefono).ToListAsync(ct)).ToHashSet();
        var aCrear = nuevos.Values.Where(c => !existentes.Contains(c.Telefono)).ToList();

        db.Contactos.AddRange(aCrear);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            return Error(409, "Alguien importó contactos al mismo tiempo. Probá de nuevo.");
        }

        log.LogInformation("Importación de contactos en el negocio {NegocioId}: {Creados} creados, {Existian} ya existían, {Rechazadas} rechazadas",
            usuario.NegocioId, aCrear.Count, existentes.Count, rechazadas.Count);
        return Results.Ok(new { creados = aCrear.Count, yaExistian = existentes.Count, rechazadas });
    }

    /// <summary>Solo dígitos, sin "+", espacios, guiones ni paréntesis; entre 11 y 15 dígitos y sin 0 inicial (con código de país). Si no, null.</summary>
    public static string? NormalizarTelefono(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var digitos = new System.Text.StringBuilder();
        foreach (var c in texto.Trim())
        {
            if (char.IsAsciiDigit(c)) digitos.Append(c);
            else if (c is ' ' or '-' or '(' or ')' or '.' or '+') continue;
            else return null;
        }
        var d = digitos.ToString();
        return d.Length is >= 11 and <= 15 && d[0] != '0' ? d : null;
    }

    /// <summary>Lee el cuerpo como texto; null si pasa del máximo.</summary>
    internal static async Task<string?> LeerCuerpo(HttpRequest pedido, CancellationToken ct)
    {
        if (pedido.ContentLength > MaxBytes) return null;
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int leidos;
        while ((leidos = await pedido.Body.ReadAsync(buffer, ct)) > 0)
        {
            ms.Write(buffer, 0, leidos);
            if (ms.Length > MaxBytes) return null;
        }
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    private static IResult Error(int estado, string mensaje) => Results.Json(new { error = mensaje }, statusCode: estado);
}
