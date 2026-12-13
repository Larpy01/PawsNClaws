namespace PawsNClaws.SyncWorker;

internal sealed class OneSignalOptions(IConfiguration configuration)
{
    internal bool Enabled { get; } = configuration.GetValue<bool>("OneSignal:Enabled");
    internal string? ApiKey { get; } = configuration["OneSignal:ApiKey"];
    internal Guid AppId { get; } = Guid.TryParse(configuration["OneSignal:AppId"], out var id) ? id : Guid.Empty;
    internal Uri? PortalUrl { get; } = Uri.TryCreate(configuration["OneSignal:PortalUrl"], UriKind.Absolute, out var url) &&
        url.Scheme == Uri.UriSchemeHttps && url.UserInfo.Length == 0 && url.Query.Length == 0 && url.Fragment.Length == 0 ? url : null;

    internal void Validate()
    {
        if (Enabled && (AppId == Guid.Empty || PortalUrl is null || string.IsNullOrWhiteSpace(ApiKey) ||
                        ApiKey.Any(char.IsWhiteSpace) || ApiKey.Any(char.IsControl)))
            throw new InvalidOperationException("Enabled OneSignal requires an AppId, server-only ApiKey, and an HTTPS PortalUrl without a query or fragment.");
    }
}
