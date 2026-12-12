using System.Text;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

namespace Asistente.Api.Taller;

/// <summary>
/// Tools de taller. <c>consultar_estado_vehiculo</c> no recibe datos de la IA: el contacto y el negocio quedan atados
/// a la tool al crearla, así que solo puede devolver vehículos de quien escribe (nunca de otro cliente).
/// </summary>
public class ToolsTaller(AppDbContext db)
{
    public const string NombreConsultarEstado = "consultar_estado_vehiculo";

    public AIFunction ConsultarEstadoVehiculo(Negocio negocio, Contacto contacto) =>
        AIFunctionFactory.Create(
            (CancellationToken ct) => ConsultarEstado(negocio.Id, contacto.Id, ct),
            NombreConsultarEstado,
            "Devuelve el estado actual de los vehículos del cliente que escribe y si están en el taller. Usala cuando pregunte por su auto (\"¿cómo va?\", \"¿está listo?\"). No necesita datos: siempre consulta solo los vehículos de este cliente.");

    public async Task<string> ConsultarEstado(Guid negocioId, Guid contactoId, CancellationToken ct)
    {
        var vehiculos = await db.Vehiculos.AsNoTracking()
            .Where(v => v.NegocioId == negocioId && v.ContactoId == contactoId)
            .OrderBy(v => v.Patente)
            .Select(v => new
            {
                v.Patente, v.Marca, v.Modelo,
                Estado = db.Ordenes.Where(o => o.VehiculoId == v.Id && o.Abierta).Select(o => o.Estado).FirstOrDefault()
            })
            .ToListAsync(ct);

        if (vehiculos.Count == 0)
            return "No hay vehículos cargados para este cliente. Decile que no lo encontrás a su nombre y ofrecé que lo contacte una persona del taller (derivar_a_humano). No des datos de ningún otro vehículo.";

        var sb = new StringBuilder("Estado de los vehículos del cliente:\n");
        foreach (var v in vehiculos)
        {
            var nombre = $"{v.Marca} {v.Modelo}".Trim();
            sb.Append($"- {(nombre.Length > 0 ? nombre + " " : "")}({v.Patente}): ");
            sb.AppendLine(v.Estado is not null && Vehiculos.EstadoEnPalabras.TryGetValue(v.Estado, out var palabras)
                ? palabras
                : "no tiene una orden abierta en el taller");
        }
        sb.Append("Respondé solo con esto. No agregues fechas de entrega ni precios: si te los piden, decí que no los tenés y ofrecé que lo contacte una persona del taller.");
        return sb.ToString();
    }
}
