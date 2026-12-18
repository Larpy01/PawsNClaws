using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PawsNClaws.Web.Services;

namespace PawsNClaws.IntegrationTests;

public sealed class BookingPushIdentityTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false, true)]
    [InlineData(false, false, false, true)]
    public async Task Raw_and_base64_private_keys_sign_valid_es256_tokens(bool base64, bool bom, bool escaped, bool sec1 = false)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = sec1 ? key.ExportECPrivateKeyPem() : key.ExportPkcs8PrivateKeyPem();
        if (escaped) pem = pem.ReplaceLineEndings(base64 ? "\\r\\n" : "\\n");
        if (bom) pem = "\uFEFF" + pem;
        var configured = base64 ? Convert.ToBase64String(Encoding.UTF8.GetBytes(pem)) : pem;
        var appId = Guid.NewGuid().ToString("D");
        var log = new CapturingLogger();
        var identity = Create(appId, configured, log);
        Assert.Empty(log.Messages);
        Assert.Equal(appId, identity.AppId);
        using var verifier = ECDsa.Create(key.ExportParameters(false));
        var token = identity.Create(Guid.NewGuid());
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = appId,
            ValidateAudience = false,
            IssuerSigningKey = new ECDsaSecurityKey(verifier),
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256]
        });
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ambiguous_or_broken_pkcs8_is_rejected_before_provider_import(bool ambiguous)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = ambiguous
            ? key.ExportPkcs8PrivateKeyPem() + "\n" + key.ExportECPrivateKeyPem()
            : PemEncoding.WriteString("PRIVATE KEY", new byte[] { 0x30, 0x00 });
        var log = new CapturingLogger();
        var identity = Create(Guid.NewGuid().ToString("D"), pem, log);
        Assert.Null(identity.AppId);
        Assert.Equal("OneSignal booking push identity unavailable: pem-import.", Assert.Single(log.Messages));
    }

    [Theory]
    [InlineData("invalid-app-id")]
    [InlineData("missing-key")]
    [InlineData("base64")]
    [InlineData("pem-import")]
    [InlineData("p256-public-key")]
    [InlineData("signing-probe")]
    public void Invalid_configuration_fails_closed_and_logs_only_the_category(string category)
    {
        using var key = ECDsa.Create(category == "p256-public-key"
            ? ECCurve.NamedCurves.nistP384 : ECCurve.NamedCurves.nistP256);
        var appId = category == "invalid-app-id" ? "invalid-app-data" : Guid.NewGuid().ToString("D");
        var value = category switch
        {
            "missing-key" => "",
            "base64" => "not-a-valid-base64-key",
            "pem-import" => Convert.ToBase64String("invalid-key-data"u8),
            "signing-probe" => key.ExportSubjectPublicKeyInfoPem(),
            _ => key.ExportPkcs8PrivateKeyPem()
        };
        var log = new CapturingLogger();
        var identity = Create(appId, value, log);
        var request = new DefaultHttpContext().Request;
        request.Scheme = "https";
        request.Host = new HostString("shop.example");
        Assert.Null(identity.AppId);
        Assert.False(identity.CanEnroll(request));
        Assert.Throws<InvalidOperationException>(() => identity.Create(Guid.NewGuid()));
        Assert.Equal($"OneSignal booking push identity unavailable: {category}.", Assert.Single(log.Messages));
    }

    private static BookingPushIdentity Create(string id, string value, CapturingLogger logger) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OneSignal:Enabled"] = "true",
            ["OneSignal:AppId"] = id,
            ["OneSignal:IdentityVerificationKey"] = value
        }).Build(), TimeProvider.System, logger);

    private sealed class CapturingLogger : ILogger<BookingPushIdentity>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Assert.Equal(LogLevel.Warning, level);
            Assert.Null(exception);
            Messages.Add(formatter(state, exception));
        }
    }
}
