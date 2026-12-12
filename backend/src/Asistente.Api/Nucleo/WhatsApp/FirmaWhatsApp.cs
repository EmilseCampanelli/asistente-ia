using System.Security.Cryptography;
using System.Text;

namespace Asistente.Api.Nucleo.WhatsApp;

/// <summary>Verifica el encabezado X-Hub-Signature-256 que manda Meta ("sha256=" + HMAC-SHA256 del cuerpo crudo).</summary>
public static class FirmaWhatsApp
{
    private const string Prefijo = "sha256=";

    public static bool Verificar(byte[] cuerpo, string? encabezado, string? appSecret)
    {
        if (string.IsNullOrEmpty(appSecret) || string.IsNullOrEmpty(encabezado)) return false;
        if (!encabezado.StartsWith(Prefijo, StringComparison.Ordinal)) return false;

        byte[] recibida;
        try { recibida = Convert.FromHexString(encabezado[Prefijo.Length..]); }
        catch (FormatException) { return false; }

        var esperada = Calcular(cuerpo, appSecret);
        return CryptographicOperations.FixedTimeEquals(esperada, recibida);
    }

    /// <summary>Calcula el HMAC-SHA256 del cuerpo. Las pruebas lo usan para generar firmas con un secreto inventado.</summary>
    public static byte[] Calcular(byte[] cuerpo, string appSecret) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), cuerpo);

    public static string Encabezado(byte[] cuerpo, string appSecret) =>
        Prefijo + Convert.ToHexStringLower(Calcular(cuerpo, appSecret));
}
