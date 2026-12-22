using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Infastructure.Features.Administration;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;

namespace PawsNClaws.Local.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SyncStatusController(TechnicalDiagnostics diagnostics, ShopDatabase shopDatabase,
    RecoverySelectionPath selection) : Controller
{
    [HttpGet("/SyncStatus"), Authorize]
    public Task<IActionResult> Index(CancellationToken token) => ReadStatusAsync(token);

    [HttpGet("/system-admin/sync-status"), Authorize(Policy = Permissions.TechnicalDashboardView)]
    public Task<IActionResult> Technical(CancellationToken token) => ReadStatusAsync(token);

    private async Task<IActionResult> ReadStatusAsync(CancellationToken token)
    {
        // The sync worker pauses while a recovery selection exists, so report that instead of "offline".
        var paused = shopDatabase.InRecoveryMode || RecoverySelection.Read(selection.Value) is not null;
        var last = await diagnostics.ReadWebsiteSyncStatusAsync(token);
        return Json(new { online = !paused && last is { Succeeded: true } &&
            last.CheckedAtUtc >= DateTime.UtcNow - WebsiteSyncStatus.MaximumAge, paused });
    }
}
