using System.ComponentModel;
using Asistente.Api.Datos;
using Asistente.Api.Nucleo.Router;
using Asistente.Api.Nucleo.WhatsApp;
using Microsoft.Extensions.AI;

namespace Asistente.Api.Nucleo.Alertas;

/// <summary>
/// Deriva una conversación a una persona: pausa al contacto 12 h, alerta al staff (con link al panel) y le avisa al cliente.
/// Lo usan la tool común <c>derivar_a_humano</c> y el tope de rondas de la IA.
/// </summary>
public class DerivadorAHumano(
    AppDbContext db,
    ClienteWhatsApp whatsApp,
    IAlertasStaff alertas,
    IConfiguration config,
    TimeProvider reloj)
{
    public const string NombreTool = "derivar_a_humano";
    public static readonly TimeSpan Pausa = TimeSpan.FromHours(12);

    public async Task Derivar(Negocio negocio, Contacto contacto, string resumen, CancellationToken ct)
    {
        var ahora = reloj.GetUtcNow().UtcDateTime;
        // Se pausa y se marca la alerta antes de avisar: así el router no vuelve a alertar por 30 minutos.
        contacto.PausadoHasta = ahora + Pausa;
        contacto.UltimaAlertaEn = ahora;
        await db.SaveChangesAsync(ct);

        var texto = string.IsNullOrWhiteSpace(resumen)
            ? "Un cliente necesita que lo atienda una persona."
            : $"Un cliente necesita que lo atienda una persona: {resumen.Trim()}";
        await alertas.AlertarStaff(negocio, texto, config["Panel:Url"] ?? "http://localhost:5173", ct);
        await whatsApp.EnviarTexto(negocio, contacto.Telefono, TextoParaElCliente(negocio), ct: ct);
    }

    public static string TextoParaElCliente(Negocio negocio) => $"Le avisé a {negocio.Nombre}, te van a responder por acá.";

    /// <summary>
    /// Tool común para la IA. <paramref name="alDerivar"/> se llama al derivar para que quien conversa corte el
    /// ciclo (el cliente ya recibió el aviso y no hay que responderle de nuevo).
    /// </summary>
    public AIFunction CrearTool(Negocio negocio, Contacto contacto, Action alDerivar) =>
        AIFunctionFactory.Create(
            async ([Description("Resumen corto de por qué se deriva y qué necesita el cliente.")] string resumen, CancellationToken ct) =>
            {
                await Derivar(negocio, contacto, resumen, ct);
                alDerivar();
                return "Derivado. Ya se avisó al cliente y al equipo.";
            },
            NombreTool,
            "Deriva la conversación a una persona del negocio. Usala cuando el cliente pide hablar con alguien o cuando no podés resolverlo con la información disponible.");
}
