using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Infastructure.Features.Administration;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;

namespace PawsNClaws.Local.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SyncStatusController(TechnicalDiagnostics diagnostics) : Controller
{
    [HttpGet("/SyncStatus"), Authorize]
    public Task<IActionResult> Index(CancellationToken token) => ReadStatusAsync(token);

    [HttpGet("/system-admin/sync-status"), Authorize(Policy = Permissions.TechnicalDashboardView)]
    public Task<IActionResult> Technical(CancellationToken token) => ReadStatusAsync(token);

    private async Task<IActionResult> ReadStatusAsync(CancellationToken token)
    {
        var last = await diagnostics.ReadWebsiteSyncStatusAsync(token);
        return Json(new { online = last is { Succeeded: true } &&
            last.CheckedAtUtc >= DateTime.UtcNow - WebsiteSyncStatus.MaximumAge });
    }
}
