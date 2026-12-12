using Asistente.Api.Datos;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.EntityFrameworkCore;

namespace Asistente.Api.Nucleo.Alertas;

/// <summary>
/// Avisa por WhatsApp a cada persona del staff con <c>recibe_alertas</c> y teléfono. Dentro de la ventana de 24 h
/// manda texto; fuera de ella, la plantilla <c>alerta_staff</c>. Las alertas no pasan por la regla de consentimiento
/// (son para el equipo, no avisos a clientes). Si falla el envío a una persona, se sigue con las demás.
/// </summary>
public class AlertasStaff(AppDbContext db, ClienteWhatsApp whatsApp, ILogger<AlertasStaff> log) : IAlertasStaff
{
    public const string PlantillaAlerta = "alerta_staff";

    public async Task AlertarStaff(Negocio negocio, string texto, string linkPanel, CancellationToken ct)
    {
        var destinatarios = await db.Staff.AsNoTracking()
            .Where(s => s.NegocioId == negocio.Id && s.RecibeAlertas && s.Telefono != null && s.Telefono != "")
            .Select(s => s.Telefono!)
            .ToListAsync(ct);

        if (destinatarios.Count == 0)
        {
            log.LogWarning("El negocio {NegocioId} no tiene staff con alertas activas", negocio.Id);
            return;
        }

        var textoCompleto = $"{texto} {linkPanel}";
        foreach (var telefono in destinatarios)
        {
            try
            {
                if (await whatsApp.DentroDeVentana24h(negocio, telefono, ct))
                    await whatsApp.EnviarTexto(negocio, telefono, textoCompleto, ct: ct);
                else
                    await whatsApp.EnviarPlantilla(negocio, telefono, PlantillaAlerta, [texto, linkPanel], ct: ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning("No se pudo alertar a una persona del staff del negocio {NegocioId}: {Error}", negocio.Id, ex.GetType().Name);
            }
        }
    }
}
