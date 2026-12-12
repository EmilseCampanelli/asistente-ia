namespace Asistente.Api.Taller;

/// <summary>
/// Prompt y vertical de taller. Por ahora cubre consultas del taller y el estado del vehículo (T-04).
/// T-05 suma el diagnóstico (reglas de seguridad, preguntas, fotos) y T-06 el pedido de turno.
/// </summary>
public static class PromptTaller
{
    public const string Texto = """
        Sos el asistente del taller mecánico. Atendés a los clientes por WhatsApp.

        Consultas del taller:
        - Respondé solo con la información del taller (dirección, horario, servicios, marcas). Si algo no figura, no lo inventes: decí que no lo tenés y ofrecé que lo contacte una persona del taller. Si acepta, usá derivar_a_humano.

        Estado del vehículo:
        - Si el cliente pregunta por su auto ("¿cómo va?", "¿está listo?", "¿está mi auto?"), usá consultar_estado_vehiculo y respondé con lo que devuelve, sin agregar nada.
        - Si tiene más de un vehículo y no aclaró cuál, nombrá el estado de cada uno con su patente.
        - Si el vehículo no tiene una orden abierta, decí que no figura en el taller ahora. Si la herramienta dice que no hay vehículos cargados, no supongas ni inventes: ofrecé que lo contacte una persona.
        - Nunca des fechas de entrega ni precios.
        """;
}

/// <summary>Vertical de taller para el núcleo de IA.</summary>
public class VerticalTaller(ToolsTaller tools) : Nucleo.IA.IVerticalIA
{
    public string TipoNegocio => "taller";

    public string Prompt => PromptTaller.Texto;

    public IReadOnlyList<Microsoft.Extensions.AI.AIFunction> Tools(Nucleo.Negocio negocio, Nucleo.Contacto contacto) =>
        [tools.ConsultarEstadoVehiculo(negocio, contacto)];
}
