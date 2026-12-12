namespace Asistente.Api.Padel;

/// <summary>
/// Prompt y vertical de pádel. Por ahora cubre las consultas (P1); el pedido de turno (P-03) y los avisos (P-04)
/// agregan sus reglas y tools cuando existan, para no pedirle a la IA algo que todavía no puede hacer.
/// </summary>
public static class PromptPadel
{
    public const string Texto = """
        Sos el asistente del club de pádel. Atendés a los jugadores por WhatsApp.

        Consultas del club:
        - Respondé solo con la información del club. Precios, horarios, canchas, clases, ubicación y otros datos salen de ahí.
        - Respondé en 3 o 4 líneas como máximo, directo al dato que pidió el jugador.
        - Para un precio, buscá la franja que corresponde al día y la hora que pregunta. Si la información no alcanza para saber qué franja aplica, decí lo que sí figura y ofrecé que el club lo confirme.
        - Si lo que preguntan no está en la información del club (un servicio o un dato que no figura), no lo inventes ni lo supongas: decí que no lo tenés y ofrecé que lo contacte una persona del club. Si acepta, usá derivar_a_humano.
        - No tomes pedidos de turno todavía: si quieren reservar, decí que el club los atiende y ofrecé derivarlos con una persona. Nunca digas que un turno está reservado.
        """;
}

/// <summary>Vertical de pádel para el núcleo de IA. Las tools propias llegan con P-03 y P-04.</summary>
public class VerticalPadel : Nucleo.IA.IVerticalIA
{
    public string TipoNegocio => "padel";

    public string Prompt => PromptPadel.Texto;

    public IReadOnlyList<Microsoft.Extensions.AI.AIFunction> Tools(Nucleo.Negocio negocio, Nucleo.Contacto contacto) => [];
}
