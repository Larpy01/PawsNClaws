using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Local.Models;

namespace PawsNClaws.Local.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SettingsController(UserManager<LocalApplicationUser> users) : Controller
{
    [HttpGet("/Settings")]
    [Authorize]
    public Task<IActionResult> Index() => ShowAsync(false);

    [HttpGet("/system-admin/settings")]
    [Authorize(Policy = Permissions.TechnicalDashboardView)]
    public Task<IActionResult> Technical() => ShowAsync(true);

    private async Task<IActionResult> ShowAsync(bool technical)
    {
        var user = await users.GetUserAsync(User);
        var name = user is null ? User.Identity?.Name : $"{user.FirstName} {user.LastName}".Trim();
        return View("Index", new WorkspaceSettings(
            string.IsNullOrWhiteSpace(name) ? (technical ? "SuperAdmin" : "Employee") : name,
            user?.Email ?? User.FindFirstValue(ClaimTypes.Email),
            User.FindAll(ClaimTypes.Role).Select(claim => claim.Value).Distinct().ToArray(),
            technical));
    }
}
