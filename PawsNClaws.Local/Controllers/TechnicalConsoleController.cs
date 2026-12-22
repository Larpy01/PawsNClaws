using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using PawsNClaws.Infastructure.Features.Administration;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Local.Models;
using System.Security.Claims;

namespace PawsNClaws.Local.Controllers;

[Route("system-admin")]
[Authorize(Policy = Permissions.TechnicalDashboardView, Roles = LocalRoles.SuperAdmin)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TechnicalConsoleController(TechnicalDiagnostics diagnostics, EmployeeAuditLogService audit,
    EmployeeManagementService employees, IConfiguration configuration,
    DatabaseRecovery recovery, RecoverySelectionPath selection, ShopDatabase shopDatabase,
    ILogger<TechnicalConsoleController> logger) : Controller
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
        ViewData["RecoveryDatabase"] = shopDatabase.InRecoveryMode ? shopDatabase.ActiveDatabase : null;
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
            return RedirectToAction(nameof(ReviewRecoveryCopy), new { database });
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

    [HttpGet("backups/recovery/{database}")]
    public async Task<IActionResult> ReviewRecoveryCopy(string database, CancellationToken token)
    {
        try
        {
            return await ReadRecoveryReviewAsync(database, token) is { } review ? View(review) : NotFound();
        }
        catch (Exception exception) when (exception is DatabaseRecoveryException or SqlException)
        {
            return RecoveryReviewFailed(exception, database);
        }
    }

    [HttpPost("backups/recovery/{database}/switch")]
    public async Task<IActionResult> SwitchRecoveryCopy(string database, string? confirmation, CancellationToken token)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        try
        {
            if (await ReadRecoveryReviewAsync(database, token) is not { } review) return NotFound();
            if (review.Selection is not null || shopDatabase.InRecoveryMode)
                TempData["TechnicalError"] = "A recovery database is already staged or active. Return to the shop database before switching to another copy.";
            else if (!review.SchemaMatches || !review.AdminMatches)
                TempData["TechnicalError"] = "This copy is ineligible for switching. Use a copy with the current schema and your current System Admin sign-in.";
            else if (!DestructiveConfirmation.Matches(confirmation, review.Copy.Database))
                TempData["TechnicalError"] = "Type the recovery database name exactly to confirm the switch.";
            else if (!RecoverySelection.TryStage(selection.Value,
                         new RecoverySelectionState(review.Copy.Database, DateTime.UtcNow, accountId)))
                TempData["TechnicalError"] = "Another switch was staged a moment ago. Review it before continuing.";
            else
            {
                shopDatabase.UseRecovery(review.Copy.Database);
                logger.LogWarning("Account {AccountId} switched the app to recovery database {Database}.",
                    accountId, review.Copy.Database);
                TempData["TechnicalSuccess"] = $"The app is now using {review.Copy.Database}. Staff may be asked to sign in again.";
            }
        }
        catch (Exception exception) when (exception is DatabaseRecoveryException or SqlException
                                              or IOException or UnauthorizedAccessException)
        {
            return RecoveryReviewFailed(exception, database);
        }
        return RedirectToAction(nameof(ReviewRecoveryCopy), new { database });
    }

    [HttpPost("backups/recovery/leave")]
    public IActionResult LeaveRecoveryMode(string? confirmation)
    {
        if (!TryGetAccountId(out var accountId)) return Forbid();
        if (!shopDatabase.InRecoveryMode && RecoverySelection.Read(selection.Value) is null)
            TempData["TechnicalError"] = "The app is already using the shop database.";
        else if (!DestructiveConfirmation.Matches(confirmation, shopDatabase.ConfiguredDatabase))
            TempData["TechnicalError"] = "Type the shop database name exactly to confirm.";
        else
        {
            var leaving = shopDatabase.ActiveDatabase;
            try
            {
                RecoverySelection.Clear(selection.Value);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return RecoveryReviewFailed(exception, leaving);
            }
            shopDatabase.UseConfigured();
            logger.LogWarning("Account {AccountId} returned from recovery database {Database} to the shop database.",
                accountId, leaving);
            TempData["TechnicalSuccess"] = $"The app is using {shopDatabase.ConfiguredDatabase} again. Changes made in {leaving} stay only in that copy.";
        }
        return RedirectToAction(nameof(Backups));
    }

    private bool TryGetAccountId(out Guid accountId) =>
    Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out accountId);

    private async Task<TechnicalRecoveryReview?> ReadRecoveryReviewAsync(string database, CancellationToken token)
    {
        if (!TryGetAccountId(out var accountId)) return null;
        if (await recovery.ReviewCopyAsync(database, accountId, token) is not { } check) return null;
        return new TechnicalRecoveryReview(check.Copy, recovery.ActiveDatabase, check.SchemaMatches, check.AdminMatches,
            check.Products, check.Sales, check.Appointments, RecoverySelection.Read(selection.Value)?.Database,
            shopDatabase.ConfiguredDatabase);
    }

    private IActionResult RecoveryReviewFailed(Exception exception, string database)
    {
        logger.LogWarning(exception, "Recovery copy {Database} could not be reviewed or staged.", database);
        TempData["TechnicalError"] = exception switch
        {
            DatabaseRecoveryException => exception.Message,
            SqlException => "SQL Server could not read the recovery copy. Check that the database is online and that the site's SQL login can access it.",
            _ => "The app could not update the recovery selection file. Check permissions on the folder that holds it."
        };
        return RedirectToAction(nameof(Backups));
    }

    [HttpGet("integrations")]
    public async Task<IActionResult> Integrations(CancellationToken token) =>
        View(await diagnostics.ReadWebsiteSyncStatusAsync(token));
}
