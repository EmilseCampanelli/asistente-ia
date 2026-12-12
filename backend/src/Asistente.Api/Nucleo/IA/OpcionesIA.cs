namespace Asistente.Api.Nucleo.IA;

/// <summary>Sección <c>IA</c> de la configuración (IA__Proveedor, IA__Modelo, IA__ApiKey).</summary>
public class OpcionesIA
{
    public const string Seccion = "IA";

    public string Proveedor { get; set; } = "anthropic";
    public string Modelo { get; set; } = "claude-haiku-4-5";
    public string ApiKey { get; set; } = "";
    public int MaxTokensSalida { get; set; } = 600;
}

/// <summary>La IA no está bien configurada. El mensaje es seguro para el log (no incluye la clave).</summary>
public class IAConfiguracionException(string mensaje) : InvalidOperationException(mensaje);
