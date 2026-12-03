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

    [HttpPost("/Settings/defaults"), Authorize, ValidateAntiForgeryToken]
    public Task<IActionResult> SaveDefaults(string? theme, string? contrast, bool sidebarExpanded) =>
        SaveDefaultsAsync(theme, contrast, sidebarExpanded, false);

    [HttpPost("/system-admin/settings/defaults"), Authorize(Policy = Permissions.TechnicalDashboardView), ValidateAntiForgeryToken]
    public Task<IActionResult> SaveTechnicalDefaults(string? theme, string? contrast, bool sidebarExpanded) =>
        SaveDefaultsAsync(theme, contrast, sidebarExpanded, true);

    private async Task<IActionResult> SaveDefaultsAsync(string? theme, string? contrast, bool expanded, bool technical)
    {
        if (!ModelState.IsValid || theme is not ("light" or "dark") || contrast is not ("standard" or "high"))
            return BadRequest("Choose valid workspace preferences.");
        var user = await users.GetUserAsync(User);
        if (user is null) return Forbid();

        var defaults = new Claim(WorkspaceAppearance.DefaultsClaim, $"{theme}|{contrast}|{(expanded ? "true" : "false")}");
        var previous = (await users.GetClaimsAsync(user)).FirstOrDefault(claim => claim.Type == defaults.Type);
        var result = previous is null
            ? await users.AddClaimAsync(user, defaults)
            : await users.ReplaceClaimAsync(user, previous, defaults);
        if (result.Succeeded) WorkspaceAppearance.ApplyDefaults(HttpContext, theme, contrast, expanded);
        TempData["WorkspaceDefaultsNotice"] = result.Succeeded
            ? "Default workspace preferences saved for this account."
            : "Your preferences could not be saved. Please try again.";
        return RedirectToAction(technical ? nameof(Technical) : nameof(Index));
    }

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
