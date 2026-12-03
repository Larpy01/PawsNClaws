using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Local.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SyncStatusController(LocalDbContext db) : Controller
{
    [HttpGet("/SyncStatus"), Authorize]
    public Task<IActionResult> Index(CancellationToken token) => ReadStatusAsync(token);

    [HttpGet("/system-admin/sync-status"), Authorize(Policy = Permissions.TechnicalDashboardView)]
    public Task<IActionResult> Technical(CancellationToken token) => ReadStatusAsync(token);

    private async Task<IActionResult> ReadStatusAsync(CancellationToken token)
    {
        var last = await db.Set<WebsiteSyncStatus>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == WebsiteSyncStatus.CurrentId, token);
        return Json(new { online = last is { Succeeded: true } &&
            last.CheckedAtUtc >= DateTime.UtcNow - WebsiteSyncStatus.MaximumAge });
    }
}
