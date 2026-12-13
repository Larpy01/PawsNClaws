using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace PawsNClaws.Web.Services;

public sealed class BookingPushIdentity
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(10);
    private readonly string? privateKey;
    private readonly TimeProvider clock;

    public BookingPushIdentity(IConfiguration configuration, TimeProvider clock, ILogger<BookingPushIdentity> logger)
    {
        this.clock = clock;
        Enabled = configuration.GetValue<bool>("OneSignal:Enabled");
        AllowLocalhost = configuration.GetValue<bool>("OneSignal:AllowLocalhost");
        if (!Guid.TryParse(configuration["OneSignal:AppId"], out var appId) || appId == Guid.Empty ||
            configuration["OneSignal:IdentityVerificationKey"] is not { Length: > 0 } configuredKey)
        {
            if (Enabled) logger.LogWarning("OneSignal booking push needs a valid app ID and identity verification key.");
            return;
        }

        try
        {
            var pem = configuredKey.Contains("-----BEGIN", StringComparison.Ordinal)
                ? configuredKey.Replace("\\n", "\n", StringComparison.Ordinal)
                : Encoding.UTF8.GetString(Convert.FromBase64String(configuredKey));
            using var signingKey = ECDsa.Create();
            signingKey.ImportFromPem(pem);
            var parameters = signingKey.ExportParameters(includePrivateParameters: true);
            if (parameters.Curve.Oid.Value != "1.2.840.10045.3.1.7" || parameters.D is not { Length: 32 })
                throw new CryptographicException("A P-256 private key is required.");
            AppId = appId.ToString("D");
            privateKey = pem;
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException or FormatException)
        {
            logger.LogWarning("OneSignal booking push identity verification could not be configured.");
        }
    }

    public bool Enabled { get; }
    public bool AllowLocalhost { get; }
    public string? AppId { get; }

    public bool CanEnroll(HttpRequest request) => Enabled && CanManageBrowser(request);

    public bool CanManageBrowser(HttpRequest request) =>
        AppId is not null && request.IsHttps && (!request.Host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || AllowLocalhost);

    public string Create(Guid customerId)
    {
        using var signingKey = ECDsa.Create();
        signingKey.ImportFromPem(privateKey ?? throw new InvalidOperationException("Booking push identity is unavailable."));
        var expiresAt = clock.GetUtcNow() + TokenLifetime;
        var claims = JsonSerializer.Serialize(new
        {
            iss = AppId,
            exp = expiresAt.ToUnixTimeSeconds(),
            identity = new { external_id = customerId.ToString("N") }
        });
        return new JsonWebTokenHandler().CreateToken(claims,
            new SigningCredentials(new ECDsaSecurityKey(signingKey), SecurityAlgorithms.EcdsaSha256)
            { CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false } });
    }
}
