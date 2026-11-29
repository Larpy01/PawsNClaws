using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Infastructure.Features.Administration;

public sealed record DatabaseBackup(DateTime FinishedAt, string Type, bool WithChecksum, bool CopyOnly);
public sealed record BackupHistory(bool Available, IReadOnlyList<DatabaseBackup> Items);
public sealed record BackupJobHistory(bool Available, IReadOnlyList<DateTime> Failures);

public sealed class TechnicalDiagnostics(LocalDbContext db)
{
    public Task<bool> CanConnectAsync(CancellationToken token) => db.Database.CanConnectAsync(token);

    public async Task<int> RetrySmsNetworkFailuresAsync(Guid actor, CancellationToken token)
    {
        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        var count = await db.Set<SmsNotification>().Where(item =>
                item.Status == SmsNotificationStatus.Pending && item.Outcome == "network_unavailable" &&
                item.NextAttemptUtc > now)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.NextAttemptUtc, now), token);
        if (count > 0)
        {
            db.EmployeeAuditLogs.Add(new EmployeeAuditLog
            {
                ActorUserId = actor, TargetUserId = actor, Action = "Security.SmsRetryScheduled",
                NewValue = count.ToString(System.Globalization.CultureInfo.InvariantCulture)
            });
            await db.SaveChangesAsync(token);
        }
        await transaction.CommitAsync(token);
        return count;
    }

    public async Task<BackupHistory> ReadBackupsAsync(CancellationToken token)
    {
        if (!db.Database.IsSqlServer()) return new(false, []);
        const string sql = """
            SELECT TOP (30) backup_finish_date, type,
                ISNULL(has_backup_checksums, CONVERT(bit, 0)), ISNULL(is_copy_only, CONVERT(bit, 0))
            FROM msdb.dbo.backupset
            WHERE database_name = DB_NAME()
              AND backup_finish_date IS NOT NULL AND ISNULL(is_damaged, 0) = 0
            ORDER BY backup_finish_date DESC, backup_set_id DESC
            """;
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        try
        {
            if (openedHere) await db.Database.OpenConnectionAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 5;
            await using var reader = await command.ExecuteReaderAsync(token);
            var records = new List<DatabaseBackup>();
            while (await reader.ReadAsync(token))
            {
                var type = reader.GetString(1) switch
                {
                    "D" => "Full database",
                    "I" => "Differential",
                    "L" => "Transaction log",
                    _ => "Other"
                };
                records.Add(new(reader.GetDateTime(0), type, reader.GetBoolean(2), reader.GetBoolean(3)));
            }
            return new(true, records);
        }
        catch (DbException)
        {
            return new(false, []);
        }
        finally
        {
            if (openedHere && connection.State == ConnectionState.Open)
                await db.Database.CloseConnectionAsync();
        }
    }

    public async Task<BackupJobHistory> ReadBackupJobFailuresAsync(string jobName, CancellationToken token)
    {
        if (!db.Database.IsSqlServer()) return new(false, []);
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        try
        {
            if (openedHere) await db.Database.OpenConnectionAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandTimeout = 5;
            command.CommandText = """
                SELECT TOP (20) h.run_date, h.run_time
                FROM msdb.dbo.sysjobhistory AS h
                INNER JOIN msdb.dbo.sysjobs AS j ON j.job_id = h.job_id
                WHERE j.name = @jobName AND h.step_id = 0 AND h.run_status = 0 AND h.run_date >= 17530101
                ORDER BY h.instance_id DESC
                """;
            var job = command.CreateParameter();
            job.ParameterName = "@jobName";
            job.DbType = DbType.String;
            job.Value = jobName;
            command.Parameters.Add(job);
            await using var reader = await command.ExecuteReaderAsync(token);
            var failures = new List<DateTime>();
            while (await reader.ReadAsync(token))
            {
                var date = reader.GetInt32(0);
                var time = reader.GetInt32(1);
                failures.Add(new DateTime(date / 10000, date / 100 % 100, date % 100,
                    time / 10000, time / 100 % 100, time % 100));
            }
            return new(true, failures);
        }
        catch (DbException)
        {
            return new(false, []);
        }
        finally
        {
            if (openedHere && connection.State == ConnectionState.Open)
                await db.Database.CloseConnectionAsync();
        }
    }
}
