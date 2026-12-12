using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Asistente.Api.Panel;

/// <summary>
/// Validación del JWT de Supabase Auth. Config: <c>Auth:SupabaseUrl</c> (emisor y JWKS remoto, con caché) y,
/// opcional, <c>Auth:Jwks</c> (JSON de claves públicas, para no ir a buscarlas; lo usan las pruebas).
/// Sin ninguna de las dos la app arranca igual y todo token se rechaza (401).
/// </summary>
public static class AutenticacionSupabase
{
    public static void AgregarAutenticacionSupabase(this IServiceCollection servicios, IConfiguration config)
    {
        var url = config["Auth:SupabaseUrl"]?.TrimEnd('/');
        var emisor = string.IsNullOrEmpty(url) ? null : $"{url}/auth/v1";
        var jwksFijo = config["Auth:Jwks"];

        ConfigurationManager<JsonWebKeySet>? jwksRemoto = null;
        if (emisor is not null && string.IsNullOrWhiteSpace(jwksFijo))
            jwksRemoto = new ConfigurationManager<JsonWebKeySet>($"{emisor}/.well-known/jwks.json", new RecuperadorJwks(), new HttpDocumentRetriever());

        servicios.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false; // "sub" queda como "sub"
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = emisor ?? "sin-configurar",
                ValidateAudience = true,
                ValidAudience = config["Auth:Audiencia"] ?? "authenticated",
                ValidateLifetime = true,
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256, SecurityAlgorithms.RsaSha256],
                IssuerSigningKeyResolver = (_, _, kid, _) =>
                {
                    var jwks = !string.IsNullOrWhiteSpace(jwksFijo)
                        ? new JsonWebKeySet(jwksFijo)
                        : jwksRemoto?.GetConfigurationAsync(CancellationToken.None).GetAwaiter().GetResult();
                    return jwks?.GetSigningKeys().Where(k => kid is null || k.KeyId == kid) ?? [];
                }
            };
        });
        servicios.AddAuthorization();
    }

    private class RecuperadorJwks : IConfigurationRetriever<JsonWebKeySet>
    {
        public async Task<JsonWebKeySet> GetConfigurationAsync(string direccion, IDocumentRetriever recuperador, CancellationToken ct) =>
            new(await recuperador.GetDocumentAsync(direccion, ct));
    }
}
