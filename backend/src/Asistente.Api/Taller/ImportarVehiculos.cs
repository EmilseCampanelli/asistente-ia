using System.Globalization;
using Asistente.Api.Nucleo;
using Asistente.Api.Panel;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Taller;

/// <summary>
/// Importación de vehículos por CSV (spec 004 A7). Columnas: <c>patente</c> y <c>telefono</c> (obligatorias), y opcionales
/// <c>nombre</c>, <c>marca</c>, <c>modelo</c>, <c>anio</c>, <c>km</c> y <c>ultimo_service</c> (aaaa-mm-dd o dd/mm/aaaa).
/// Nunca marca <c>acepta_avisos</c>: los clientes nuevos quedan sin consentimiento y a los que ya existen no se les cambia nada.
/// Un vehículo cuya patente ya existe en el negocio se cuenta en <c>yaExistian</c> y no se modifica.
/// Las filas rechazadas se informan con número y motivo, sin datos personales.
/// </summary>
public partial class Vehiculos
{
    private static readonly string[] FormatosFecha = ["yyyy-MM-dd", "d/M/yyyy"];

    public async Task<IResult> Importar(UsuarioActual usuario, HttpRequest pedido, CancellationToken ct)
    {
        var texto = await ContactosPanel.LeerCuerpo(pedido, ct);
        if (texto is null) return Error(413, $"El archivo es demasiado grande (máximo {ContactosPanel.MaxBytes / 1024} KB).");

        var filas = LectorCsv.Leer(texto);
        if (filas.Count == 0) return Error(400, "El archivo está vacío. La primera fila tiene que tener los nombres de las columnas.");

        var columnas = filas[0].Select(LectorCsv.NormalizarEncabezado).ToList();
        var iPatente = columnas.IndexOf("patente");
        var iTelefono = columnas.IndexOf("telefono");
        var iNombre = columnas.IndexOf("nombre");
        var iMarca = columnas.IndexOf("marca");
        var iModelo = columnas.IndexOf("modelo");
        var iAnio = columnas.IndexOf("anio");
        var iKm = columnas.IndexOf("km");
        var iService = columnas.IndexOf("ultimo_service");
        if (iPatente < 0) return Error(400, "Falta la columna patente.");
        if (iTelefono < 0) return Error(400, "Falta la columna telefono.");
        if (filas.Count - 1 > ContactosPanel.MaxFilas) return Error(400, $"Hay más de {ContactosPanel.MaxFilas} filas. Dividí el archivo.");

        var hoy = HoyLocal(usuario);
        var intervalo = IntervaloPorDefecto(await db.Negocios.AsNoTracking().SingleAsync(n => n.Id == usuario.NegocioId, ct));

        var rechazadas = new List<object>();
        var validas = new Dictionary<string, (Vehiculo Vehiculo, string Telefono, string? Nombre)>();
        for (var i = 1; i < filas.Count; i++)
        {
            var fila = filas[i];
            var numeroFila = i + 1; // como en una planilla: la 1 es el encabezado
            string? Celda(int indice) => indice >= 0 && indice < fila.Count ? Limpiar(fila[indice]) : null;
            bool Rechazar(string motivo) { rechazadas.Add(new { fila = numeroFila, motivo }); return true; }

            var patente = NormalizarPatente(Celda(iPatente));
            if (!PatenteValida().IsMatch(patente) && Rechazar("Patente inválida (solo letras y números, de 5 a 8 caracteres).")) continue;

            var telefono = ContactosPanel.NormalizarTelefono(Celda(iTelefono));
            if (telefono is null && Rechazar("Teléfono inválido (usá el formato con código de país, por ejemplo 5491112345678).")) continue;

            var nombre = Celda(iNombre);
            if (nombre is { Length: > ContactosPanel.MaxLargoNombre } && Rechazar($"El nombre pasa de {ContactosPanel.MaxLargoNombre} caracteres.")) continue;

            var marca = Celda(iMarca);
            var modelo = Celda(iModelo);
            if ((marca is { Length: > 50 } || modelo is { Length: > 50 }) && Rechazar("La marca y el modelo no pueden pasar de 50 caracteres.")) continue;

            short? anio = null;
            if (Celda(iAnio) is { } textoAnio)
            {
                if ((!short.TryParse(textoAnio, NumberStyles.None, CultureInfo.InvariantCulture, out var a) || a < 1950 || a > hoy.Year + 1) && Rechazar("El año no es válido.")) continue;
                anio = short.Parse(textoAnio, CultureInfo.InvariantCulture);
            }

            int? km = null;
            if (Celda(iKm) is { } textoKm)
            {
                if (!int.TryParse(textoKm, NumberStyles.None, CultureInfo.InvariantCulture, out var k) && Rechazar("El kilometraje no es válido.")) continue;
                km = int.Parse(textoKm, CultureInfo.InvariantCulture);
            }

            DateOnly? ultimoService = null;
            if (Celda(iService) is { } textoFecha)
            {
                if (!DateOnly.TryParseExact(textoFecha, FormatosFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) && Rechazar("La fecha del último service no es válida (usá aaaa-mm-dd o dd/mm/aaaa).")) continue;
                ultimoService = DateOnly.ParseExact(textoFecha, FormatosFecha, CultureInfo.InvariantCulture);
                if (ultimoService > hoy && Rechazar("La fecha del último service no puede ser futura.")) continue;
            }

            if (validas.ContainsKey(patente) && Rechazar("Patente repetida en el archivo.")) continue;

            validas[patente] = (new Vehiculo
            {
                Id = Guid.NewGuid(), NegocioId = usuario.NegocioId, Patente = patente, Marca = marca, Modelo = modelo,
                Anio = anio, Km = km, UltimoService = ultimoService, IntervaloMeses = (short)intervalo
            }, telefono!, nombre);
        }

        var patentes = validas.Keys.ToList();
        var existentes = (await db.Vehiculos.AsNoTracking()
            .Where(v => v.NegocioId == usuario.NegocioId && patentes.Contains(v.Patente))
            .Select(v => v.Patente).ToListAsync(ct)).ToHashSet();
        var aCrear = validas.Where(p => !existentes.Contains(p.Key)).Select(p => p.Value).ToList();

        // Clientes: se reutilizan por teléfono; los nuevos se crean sin consentimiento.
        var telefonos = aCrear.Select(v => v.Telefono).Distinct().ToList();
        var contactos = await db.Contactos.Where(c => c.NegocioId == usuario.NegocioId && telefonos.Contains(c.Telefono))
            .ToDictionaryAsync(c => c.Telefono, ct);
        var ahora = reloj.GetUtcNow().UtcDateTime;
        foreach (var (vehiculo, telefono, nombre) in aCrear)
        {
            if (!contactos.TryGetValue(telefono, out var contacto))
            {
                contacto = new Contacto { Id = Guid.NewGuid(), NegocioId = usuario.NegocioId, Telefono = telefono, Nombre = nombre, CreadoEn = ahora };
                contactos[telefono] = contacto;
                db.Contactos.Add(contacto);
            }
            vehiculo.ContactoId = contacto.Id;
            db.Vehiculos.Add(vehiculo);
        }

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            return Error(409, "Alguien importó vehículos al mismo tiempo. Probá de nuevo.");
        }

        log.LogInformation("Importación de vehículos en el negocio {NegocioId}: {Creados} creados, {Existian} ya existían, {Rechazadas} rechazadas",
            usuario.NegocioId, aCrear.Count, existentes.Count, rechazadas.Count);
        return Results.Ok(new { creados = aCrear.Count, yaExistian = existentes.Count, rechazadas });
    }
}
