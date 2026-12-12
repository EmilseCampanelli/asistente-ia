using Microsoft.Extensions.AI;

namespace Asistente.Api.Nucleo.IA;

/// <summary>Lo que cada vertical (pádel, taller) aporta a la IA: su prompt y sus tools.</summary>
public interface IVerticalIA
{
    /// <summary>Tipo de negocio al que atiende: padel | taller.</summary>
    string TipoNegocio { get; }

    string Prompt { get; }

    IReadOnlyList<AIFunction> Tools(Negocio negocio, Contacto contacto);
}
