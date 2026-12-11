using System.Security.Claims;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Application.Features.Notifications;
using PawsNClaws.Infastructure.Features.Administration;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Local.Models;

namespace PawsNClaws.Local.Controllers;

[Route("system-admin")]
[Authorize(Policy = Permissions.TechnicalDashboardView, Roles = LocalRoles.SuperAdmin)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TechnicalConsoleController(TechnicalDiagnostics diagnostics, EmployeeAuditLogService audit,
    EmployeeManagementService employees, ISmsQueueStatus sms, IConfiguration configuration,
    DatabaseRecovery recovery, ILogger<TechnicalConsoleController> logger) : Controller
{
    [HttpGet("audit")]
    public async Task<IActionResult> Audit(Guid? account, string? @event, DateOnly? from, DateOnly? through,
        CancellationToken token, int page = 1)
    {
        if (!ModelState.IsValid || page < 1 || from > through ||
            from == DateOnly.MinValue || through == DateOnly.MinValue || through == DateOnly.MaxValue)
            return BadRequest("Choose a valid audit filter.");
        var filter = new TechnicalAuditFilter(account, @event, from, through);
        var records = await audit.GetSystemPageAsync(page, account, @event,
            from is { } start ? PhilippineDateTime.ToUtc(start.ToDateTime(TimeOnly.MinValue)) : null,
            through is { } end ? PhilippineDateTime.ToUtc(end.AddDays(1).ToDateTime(TimeOnly.MinValue)) : null, token);
        return View(new TechnicalAudit(filter, records, await employees.GetSystemDirectoryAsync(token)));
    }

    [HttpGet("health")]
    public async Task<IActionResult> Health(CancellationToken token)
    {
        var connected = await diagnostics.CanConnectAsync(token);
        var backups = connected ? await diagnostics.ReadBackupsAsync(token) : null;
        var storageRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        long? availableStorage = null;
        if (!string.IsNullOrEmpty(storageRoot))
        {
            try { availableStorage = new DriveInfo(storageRoot).AvailableFreeSpace; }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
        return View(new TechnicalHealth(connected, typeof(TechnicalConsoleController).Assembly.GetName().Version?.ToString() ?? "Unknown",
            availableStorage, backups?.Items.FirstOrDefault()?.FinishedAt));
    }

    [HttpGet("backups")]
    public async Task<IActionResult> Backups(CancellationToken token)
    {
        var job = configuration["Backups:SqlAgentJobName"]?.Trim();
        return View(new TechnicalBackups(await diagnostics.ReadBackupsAsync(token),
            string.IsNullOrEmpty(job) ? null : await diagnostics.ReadBackupJobFailuresAsync(job, token),
            await recovery.ListVersionsAsync(token)));
    }

    [HttpPost("backups/create")]
    public async Task<IActionResult> CreateBackup(CancellationToken token)
    {
        try
        {
            await recovery.BackupAsync(configuration["Backups:Directory"], token);
            logger.LogInformation("Database backup created by account {AccountId}.", User.FindFirstValue(ClaimTypes.NameIdentifier));
            TempData["TechnicalSuccess"] = "Full database backup created.";
        }
        catch (DatabaseRecoveryException exception)
        {
            TempData["TechnicalError"] = exception.Message;
        }
        catch (SqlException exception)
        {
            logger.LogWarning("SQL Server could not complete the database backup. Error {SqlError}.", exception.Number);
            TempData["TechnicalError"] = "SQL Server could not complete the backup. Check backup permissions, the destination directory, and available space.";
        }
        return RedirectToAction(nameof(Backups));
    }

    [HttpPost("backups/restore-copy")]
    public async Task<IActionResult> RestoreCopy(Guid? backupId, string? confirmation, CancellationToken token)
    {
        if (!ModelState.IsValid || !backupId.HasValue || backupId == Guid.Empty)
        {
            TempData["TechnicalError"] = "Select a backup version to restore.";
            return RedirectToAction(nameof(Backups));
        }
        try
        {
            var version = (await recovery.ListVersionsAsync(token)).Items.FirstOrDefault(item => item.Id == backupId.Value);
            if (version is null || !DestructiveConfirmation.Matches(confirmation, DestructiveConfirmation.RecoveryLabel(version.FinishedAt)))
            {
                TempData["TechnicalError"] = "Type the selected backup's timestamp to confirm creation of the recovery copy.";
                return RedirectToAction(nameof(Backups));
            }
            var database = await recovery.RestoreCopyAsync(backupId.Value, token);
            logger.LogInformation("Recovery copy {Database} restored from backup {BackupId} by account {AccountId}.",
                database, backupId, User.FindFirstValue(ClaimTypes.NameIdentifier));
            TempData["TechnicalSuccess"] = $"Backup restored to {database}. Review the recovery database before switching the app to it.";
        }
        catch (DatabaseRecoveryException exception)
        {
            TempData["TechnicalError"] = exception.Message;
        }
        catch (SqlException exception)
        {
            var errorNumbers = exception.Errors.Cast<SqlError>().Select(error => error.Number).Distinct().ToArray();
            var errorCodes = string.Join(", ", errorNumbers);
            logger.LogWarning(exception, "SQL Server could not complete restore for backup {BackupId}. Errors {SqlErrors}.",
                backupId, errorCodes);
            var detail = errorNumbers.Contains(262)
                ? "The site's SQL login needs permission to create the recovery database. Ask the SQL Server administrator to review restore access."
                : "Check the SQL Server log for the failed step, then verify that the backup is readable and the recovery directories have space.";
            TempData["TechnicalError"] = $"SQL Server could not restore the recovery copy (error {errorCodes}). {detail}";
        }
        return RedirectToAction(nameof(Backups));
    }

    [HttpGet("integrations")]
    public async Task<IActionResult> Integrations(CancellationToken token) =>
        View(new TechnicalIntegrations(configuration.GetValue<bool>("TextBee:Enabled"), await sms.ListAsync(token)));

    [HttpPost("integrations/retry-sms")]
    public async Task<IActionResult> RetrySms(CancellationToken token)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        if (!configuration.GetValue<bool>("TextBee:Enabled"))
            return BadRequest("SMS dispatch is disabled.");
        var count = await diagnostics.RetrySmsNetworkFailuresAsync(actor, token);
        TempData["TechnicalSuccess"] = count == 0 ? "No network failures are waiting for a retry." :
            $"Queued {count} SMS notification(s) for the next dispatch cycle.";
        return RedirectToAction(nameof(Integrations));
    }
}
