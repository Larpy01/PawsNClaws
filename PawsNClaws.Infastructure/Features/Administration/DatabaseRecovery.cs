using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Infastructure.Features.Administration;

public sealed record RecoveryVersion(Guid Id, DateTime FinishedAt);
public sealed record RecoveryVersions(bool Available, IReadOnlyList<RecoveryVersion> Items);
public sealed class DatabaseRecoveryException(string message) : Exception(message);

public sealed class DatabaseRecovery(LocalDbContext db)
{
    private const string BackupName = "Paws N' Claws Maintenance full backup";
    private const string ManagedMedia = """
        FROM msdb.dbo.backupset AS b
        INNER JOIN msdb.dbo.backupmediaset AS m ON m.media_set_id = b.media_set_id
        INNER JOIN msdb.dbo.backupmediafamily AS f ON f.media_set_id = m.media_set_id
        WHERE b.database_name = DB_NAME() AND b.name = @backupName AND b.type = 'D'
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
