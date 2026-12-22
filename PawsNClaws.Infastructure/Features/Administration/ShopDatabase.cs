using Microsoft.Data.SqlClient;

namespace PawsNClaws.Infastructure.Features.Administration;

/// <summary>
/// Decides which database new requests use: the configured shop database, or a recovery copy.
/// Changing it takes effect on the next request, so switching to a recovery copy and returning
/// to the shop database need no restart. The recovery-selection file keeps the choice across restarts.
/// </summary>
public sealed class ShopDatabase
{
    private sealed record Target(string Database, string ConnectionString);

    private readonly string baseConnection;
    private readonly Target configured;
    private volatile Target current;

    public ShopDatabase(string? configuredConnection, string? recoveryDatabase = null)
    {
        baseConnection = configuredConnection ?? "";
        configured = Describe(new SqlConnectionStringBuilder(baseConnection).InitialCatalog);
        current = recoveryDatabase is not null && RecoverySelection.IsRecoveryName(recoveryDatabase)
            ? Describe(recoveryDatabase)
            : configured;
    }

    /// <summary>The shop database named in appsettings.</summary>
    public string ConfiguredDatabase => configured.Database;

    /// <summary>The database new requests use right now.</summary>
    public string ActiveDatabase => current.Database;

    public string ConnectionString => current.ConnectionString;

    public bool InRecoveryMode => !string.Equals(current.Database, configured.Database, StringComparison.Ordinal);

    public void UseRecovery(string database)
    {
        if (!RecoverySelection.IsRecoveryName(database))
            throw new ArgumentException("Only a recovery database can be used.", nameof(database));
        current = Describe(database);
    }

    public void UseConfigured() => current = configured;

    private Target Describe(string database) =>
        new(database, new SqlConnectionStringBuilder(baseConnection) { InitialCatalog = database }.ConnectionString);
}
