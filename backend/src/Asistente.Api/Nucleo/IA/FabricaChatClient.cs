using Anthropic;
using Microsoft.Extensions.AI;

namespace Asistente.Api.Nucleo.IA;

/// <summary>
/// Crea el <see cref="IChatClient"/> según <c>IA:Proveedor</c>. Para sumar otro proveedor se agrega
/// un caso acá; el resto del código solo conoce <see cref="IChatClient"/>.
/// </summary>
public static class FabricaChatClient
{
    public const string Anthropic = "anthropic";

    public static IChatClient Crear(OpcionesIA opciones)
    {
        var proveedor = (opciones.Proveedor ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(opciones.Modelo))
            throw new IAConfiguracionException("Falta configurar IA:Modelo.");

        switch (proveedor)
        {
            case Anthropic:
                if (string.IsNullOrWhiteSpace(opciones.ApiKey))
                    throw new IAConfiguracionException("Falta configurar IA:ApiKey (user-secrets o variable IA__ApiKey).");
                return new AnthropicClient { ApiKey = opciones.ApiKey }
                    .AsIChatClient(opciones.Modelo, opciones.MaxTokensSalida);
            default:
                throw new IAConfiguracionException($"Proveedor de IA no soportado: '{opciones.Proveedor}'.");
        }
    }
}
