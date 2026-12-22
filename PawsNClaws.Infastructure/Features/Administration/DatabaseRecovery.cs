using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;
using System.Data;
using System.Globalization;

namespace PawsNClaws.Infastructure.Features.Administration;

public sealed record RecoveryVersion(Guid Id, DateTime FinishedAt);
public sealed record RecoveryVersions(bool Available, IReadOnlyList<RecoveryVersion> Items);
public sealed record RecoveryCopy(string Database, DateTime BackupFinishedAt, DateTime RestoredAt);

public sealed record RecoveryCopyCheck(RecoveryCopy Copy, bool SchemaMatches, bool AdminMatches,
    long Products, long Sales, long Appointments);
public sealed class DatabaseRecoveryException(string message) : Exception(message);

public sealed class DatabaseRecovery(LocalDbContext db, ShopDatabase? shop = null)
{
    private const string BackupName = "Paws N' Claws Maintenance full backup";
    private const string ManagedMedia = """
        FROM msdb.dbo.backupset AS b
        INNER JOIN msdb.dbo.backupmediaset AS m ON m.media_set_id = b.media_set_id
        INNER JOIN msdb.dbo.backupmediafamily AS f ON f.media_set_id = m.media_set_id
        WHERE b.database_name IN (DB_NAME(), @sourceDatabase) AND b.name = @backupName AND b.type = 'D'
          AND b.is_copy_only = 1 AND b.has_backup_checksums = 1 AND b.is_damaged = 0
          AND b.backup_finish_date IS NOT NULL AND m.media_family_count = 1
          AND f.device_type = 2 AND f.mirror = 0
        """;

    public async Task<RecoveryVersions> ListVersionsAsync(CancellationToken token)
    {
        if (!db.Database.IsSqlServer()) return new(false, []);
        try
        {
            await using var connection = await OpenAsync(token);
            await using var command = Command(connection,
                "SELECT TOP (30) b.backup_set_uuid, b.backup_finish_date\n" + ManagedMedia +
                "\nORDER BY b.backup_finish_date DESC, b.backup_set_id DESC", 5);
            Add(command, "@backupName", SqlDbType.NVarChar, BackupName);
            Add(command, "@sourceDatabase", SqlDbType.NVarChar, shop?.ConfiguredDatabase ?? "");
            await using var reader = await command.ExecuteReaderAsync(token);
            var versions = new List<RecoveryVersion>();
            while (await reader.ReadAsync(token))
                versions.Add(new(reader.GetGuid(0), reader.GetDateTime(1)));
            return new(true, versions);
        }
        catch (SqlException)
        {
            return new(false, []);
        }
        catch (DatabaseRecoveryException)
        {
            return new(false, []);
        }
    }

    public async Task BackupAsync(string? directory, CancellationToken token)
    {
        await using var connection = await OpenAsync(token);
        var destination = string.IsNullOrWhiteSpace(directory)
            ? await ReadDefaultPathAsync(connection, "InstanceDefaultBackupPath", token)
            : directory.Trim();
        var filename = $"PawsNClaws-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.bak";
        await using var command = Command(connection,
            "BACKUP DATABASE @database TO DISK = @path WITH COPY_ONLY, CHECKSUM, NAME = @backupName");
        Add(command, "@database", SqlDbType.NVarChar, connection.Database);
        Add(command, "@path", SqlDbType.NVarChar, ServerPath(destination, filename));
        Add(command, "@backupName", SqlDbType.NVarChar, BackupName);
        await command.ExecuteNonQueryAsync(token);
    }

    public async Task<string> RestoreCopyAsync(Guid backupId, CancellationToken token)
    {
        await using var connection = await OpenAsync(token);
        string path;
        int position;
        await using (var find = Command(connection,
            "SELECT f.physical_device_name, b.position\n" + ManagedMedia + "\nAND b.backup_set_uuid = @id", 5))
        {
            Add(find, "@backupName", SqlDbType.NVarChar, BackupName);
            Add(find, "@sourceDatabase", SqlDbType.NVarChar, shop?.ConfiguredDatabase ?? "");
            Add(find, "@id", SqlDbType.UniqueIdentifier, backupId);
            await using var reader = await find.ExecuteReaderAsync(token);
            if (!await reader.ReadAsync(token))
                throw new DatabaseRecoveryException("Choose an available full backup from Maintenance.");
            path = reader.GetString(0);
            position = reader.GetInt32(1);
        }

        connection.ChangeDatabase("master");
        var name = $"PawsNClaws_Recovery_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}";
        var dataPath = await ReadDefaultPathAsync(connection, "InstanceDefaultDataPath", token);
        var logPath = await ReadDefaultPathAsync(connection, "InstanceDefaultLogPath", token);
        var moves = new List<string>();
        await using (var files = Command(connection, "RESTORE FILELISTONLY FROM DISK = @path WITH FILE = @position"))
        {
            Add(files, "@path", SqlDbType.NVarChar, path);
            Add(files, "@position", SqlDbType.Int, position);
            await using var reader = await files.ExecuteReaderAsync(token);
            var logicalName = reader.GetOrdinal("LogicalName");
            var fileType = reader.GetOrdinal("Type");
            while (await reader.ReadAsync(token))
            {
                var type = reader.GetString(fileType);
                if (type is not ("D" or "L"))
                    throw new DatabaseRecoveryException("This backup contains a file type that Maintenance cannot relocate.");
                var extension = type == "L" ? ".ldf" : moves.Count == 0 ? ".mdf" : ".ndf";
                var file = name + "_" + moves.Count.ToString(CultureInfo.InvariantCulture) + extension;
                var target = ServerPath(type == "L" ? logPath : dataPath, file);
                moves.Add($"MOVE {SqlLiteral(reader.GetString(logicalName))} TO {SqlLiteral(target)}");
            }
        }
        if (moves.Count == 0) throw new DatabaseRecoveryException("The backup contains no database files.");

        var options = "WITH FILE = @position, CHECKSUM, " + string.Join(", ", moves);
        await using (var verify = Command(connection, "RESTORE VERIFYONLY FROM DISK = @path " + options))
        {
            Add(verify, "@path", SqlDbType.NVarChar, path);
            Add(verify, "@position", SqlDbType.Int, position);
            await verify.ExecuteNonQueryAsync(token);
        }

        await using var restore = Command(connection, "RESTORE DATABASE @target FROM DISK = @path " + options + ", RECOVERY");
        Add(restore, "@target", SqlDbType.NVarChar, name);
        Add(restore, "@path", SqlDbType.NVarChar, path);
        Add(restore, "@position", SqlDbType.Int, position);
        await restore.ExecuteNonQueryAsync(token);
        return name;
    }

    /// <summary>The database this app is connected to right now.</summary>
    public string ActiveDatabase => new SqlConnectionStringBuilder(db.Database.GetConnectionString()).InitialCatalog;

    public async Task<RecoveryCopyCheck?> ReviewCopyAsync(string database, Guid adminId, CancellationToken token)
    {
        if (!RecoverySelection.IsRecoveryName(database)) return null;
        var copy = await FindCopyAsync(database, token);
        if (copy is null) return null;

        var adminHash = await db.Users.AsNoTracking()
            .Where(user => user.Id == adminId && user.IsActive)
            .Select(user => user.PasswordHash)
            .SingleOrDefaultAsync(token);

        await using var connection = await OpenCopyAsync(copy.Database, token);
        var schemaMatches = await SchemaMatchesAsync(connection, token);
        var adminMatches = adminHash is not null && await AdminMatchesAsync(connection, adminId, adminHash, token);
        long products = 0, sales = 0, appointments = 0;
        if (schemaMatches)
        {
            products = await CountAsync(connection, "Products", token);
            sales = await CountAsync(connection, "RetailSales", token);
            appointments = await CountAsync(connection, "GroomingAppointments", token);
        }
        return new(copy, schemaMatches, adminMatches, products, sales, appointments);
    }

    private async Task<RecoveryCopy?> FindCopyAsync(string database, CancellationToken token)
    {
        await using var connection = await OpenAsync(token);
        await using var command = Command(connection, """
            SELECT TOP (1) d.name, b.backup_finish_date, h.restore_date
            FROM sys.databases AS d
            INNER JOIN msdb.dbo.restorehistory AS h ON h.destination_database_name = d.name
            INNER JOIN msdb.dbo.backupset AS b ON b.backup_set_id = h.backup_set_id
            WHERE d.name = @database AND d.state = 0 AND HAS_DBACCESS(d.name) = 1
              AND b.name = @backupName AND b.type = 'D'
            ORDER BY h.restore_date DESC
            """, 10);
        Add(command, "@database", SqlDbType.NVarChar, database);
        Add(command, "@backupName", SqlDbType.NVarChar, BackupName);
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token)
            ? new RecoveryCopy(reader.GetString(0), reader.GetDateTime(1), reader.GetDateTime(2))
            : null;
    }

    private async Task<SqlConnection> OpenCopyAsync(string database, CancellationToken token)
    {
        if (!RecoverySelection.IsRecoveryName(database))
            throw new DatabaseRecoveryException("Only a recovery copy can be reviewed.");
        var settings = new SqlConnectionStringBuilder(db.Database.GetConnectionString())
        {
            Pooling = false,
            InitialCatalog = database
        };
        var connection = new SqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(token);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task<bool> SchemaMatchesAsync(SqlConnection connection, CancellationToken token)
    {
        var expected = db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        var applied = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            await using var command = Command(connection, "SELECT [MigrationId] FROM [dbo].[__EFMigrationsHistory]", 30);
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) applied.Add(reader.GetString(0));
        }
        catch (SqlException exception) when (exception.Number == 208)
        {
            return false; // no migration history: not a database this app created
        }
        return applied.SetEquals(expected);
    }

    private static async Task<bool> AdminMatchesAsync(SqlConnection connection, Guid adminId, string passwordHash,
        CancellationToken token)
    {
        try
        {
            await using var command = Command(connection, """
                SELECT COUNT_BIG(*)
                FROM [dbo].[AspNetUsers] AS u
                INNER JOIN [dbo].[AspNetUserRoles] AS ur ON ur.UserId = u.Id
                INNER JOIN [dbo].[AspNetRoles] AS r ON r.Id = ur.RoleId
                WHERE u.Id = @id AND u.IsActive = 1 AND u.PasswordHash = @hash AND r.NormalizedName = @role
                  AND (u.LockoutEnd IS NULL OR u.LockoutEnd <= SYSDATETIMEOFFSET())
                """, 30);
            Add(command, "@id", SqlDbType.UniqueIdentifier, adminId);
            Add(command, "@hash", SqlDbType.NVarChar, passwordHash);
            Add(command, "@role", SqlDbType.NVarChar, LocalRoles.SuperAdmin.ToUpperInvariant());
            return (long)(await command.ExecuteScalarAsync(token))! > 0;
        }
        catch (SqlException exception) when (exception.Number is 207 or 208)
        {
            return false; // missing column or table: the copy's schema differs
        }
    }

    private static async Task<long> CountAsync(SqlConnection connection, string table, CancellationToken token)
    {
        // `table` is always a literal from ReviewCopyAsync, never user input.
        await using var command = Command(connection, $"SELECT COUNT_BIG(*) FROM [dbo].[{table}]", 60);
        return (long)(await command.ExecuteScalarAsync(token))!;
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken token)
    {
        if (!db.Database.IsSqlServer())
            throw new DatabaseRecoveryException("Database maintenance requires SQL Server.");
        var settings = new SqlConnectionStringBuilder(db.Database.GetConnectionString()) { Pooling = false };
        if (string.IsNullOrWhiteSpace(settings.InitialCatalog) ||
            new[] { "master", "model", "msdb", "tempdb" }.Contains(settings.InitialCatalog, StringComparer.OrdinalIgnoreCase))
            throw new DatabaseRecoveryException("Maintenance requires a dedicated local shop database.");

        var connection = new SqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(token);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task<string> ReadDefaultPathAsync(SqlConnection connection, string property, CancellationToken token)
    {
        await using var command = Command(connection, "SELECT CONVERT(nvarchar(4000), SERVERPROPERTY(@property))", 5);
        Add(command, "@property", SqlDbType.NVarChar, property);
        return await command.ExecuteScalarAsync(token) is string value && !string.IsNullOrWhiteSpace(value)
            ? value : throw new DatabaseRecoveryException("SQL Server did not provide a default storage directory.");
    }

    private static string ServerPath(string directory, string filename) =>
        directory.TrimEnd('\\', '/') + (directory.StartsWith('/') ? '/' : '\\') + filename;

    private static string SqlLiteral(string value) => "N'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static SqlCommand Command(SqlConnection connection, string sql, int timeout = 600) =>
        new(sql, connection) { CommandTimeout = timeout };

    private static void Add(SqlCommand command, string name, SqlDbType type, object value) =>
        command.Parameters.Add(name, type).Value = value;
}
