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
        if (!Guid.TryParse(configuration["OneSignal:AppId"], out var appId) || appId == Guid.Empty)
        {
            if (Enabled) LogFailure("invalid-app-id");
            return;
        }
        var configuredKey = configuration["OneSignal:IdentityVerificationKey"];
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            if (Enabled) LogFailure("missing-key");
            return;
        }

        var stage = "base64";
        try
        {
            var pem = configuredKey.Trim().TrimStart('\uFEFF');
            if (!pem.Contains("-----BEGIN", StringComparison.Ordinal))
                pem = Encoding.UTF8.GetString(Convert.FromBase64String(pem));
            pem = pem.Trim().TrimStart('\uFEFF')
                .Replace("\\r\\n", "\n", StringComparison.Ordinal)
                .Replace("\\n", "\n", StringComparison.Ordinal);

            stage = "provider-create";
            using var signingKey = ECDsa.Create();
            stage = "pem-import";
            using var importer = new PemImporter(signingKey, () => stage = "parameter-import");
            importer.ImportFromPem(pem);

            // A host may permit signing without permitting private key export.
            stage = "p256-public-key";
            var parameters = signingKey.ExportParameters(includePrivateParameters: false);
            if (parameters.Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value ||
                parameters.Q.X is not { Length: 32 } || parameters.Q.Y is not { Length: 32 })
            {
                LogFailure(stage);
                return;
            }

            stage = "signing-probe";
            using var verifier = ECDsa.Create(parameters);
            ReadOnlySpan<byte> probe = "PawsNClaws booking identity check"u8;
            var signature = signingKey.SignData(probe, HashAlgorithmName.SHA256);
            if (!verifier.VerifyData(probe, signature, HashAlgorithmName.SHA256))
            {
                LogFailure(stage);
                return;
            }

            AppId = appId.ToString("D");
            privateKey = pem;
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException or FormatException
            or NotSupportedException or InvalidOperationException)
        {
            LogFailure(stage);
        }

        // Never log configuration values, key material or cryptographic exception text.
        void LogFailure(string category) =>
            logger.LogWarning("OneSignal booking push identity unavailable: {Category}.", category);
    }

    // Let ECAlgorithm decode PKCS#8 and SEC1 using the framework parser. The
    // platform provider only imports EC parameters, avoiding native PKCS#8
    // import restrictions under IIS. ECAlgorithm clears the private scalar
    // immediately after ImportParameters returns.
    private sealed class PemImporter(ECDsa target, Action? onParameters = null) : ECAlgorithm
    {
        public override void ImportParameters(ECParameters parameters)
        {
            onParameters?.Invoke();
            target.ImportParameters(parameters);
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
        using var importer = new PemImporter(signingKey);
        importer.ImportFromPem(privateKey ?? throw new InvalidOperationException("Booking push identity is unavailable."));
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
