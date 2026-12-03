using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Infastructure.Identity.Cloud;
using PawsNClaws.Web.Models;
using PawsNClaws.Web.Services;

namespace PawsNClaws.Web.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CustomerProfileController(
    UserManager<CloudApplicationUser> users, SignInManager<CloudApplicationUser> signIn, CustomerProfileService profiles) : Controller
{
    [HttpGet("/Account/Profile")]
    public async Task<IActionResult> Index(CancellationToken token)
    {
        var user = await users.GetUserAsync(User);
        return user?.CustomerId is Guid id && await profiles.ReadAsync(id, token) is { } details
            ? View(new CustomerProfilePage(details, new())) : Forbid();
    }

    [HttpPost("/Account/Profile/Details")]
    public async Task<IActionResult> SaveDetails([Bind(Prefix = "Details")] CustomerDetailsForm input, CancellationToken token)
    {
        var user = await users.GetUserAsync(User);
        if (user?.CustomerId is not Guid id) return Forbid();
        if (ModelState.IsValid)
        {
            var (result, emailChanged) = await profiles.SaveAsync(user, id, input, token);
            if (result.Succeeded)
            {
                if (emailChanged) return await SignInAgainAsync("Email updated. Sign in with your new email address.");
                TempData["PortalMessage"] = "Profile details saved.";
                return RedirectToAction(nameof(Index));
            }
            foreach (var error in result.Errors)
                ModelState.AddModelError(error.Code switch
                {
                    "PasswordMismatch" => "Details.CurrentPassword",
                    "DuplicateEmail" or "DuplicateUserName" or "InvalidEmail" or "InvalidUserName" => "Details.Email",
                    _ => "Details"
                }, error.Description);
        }
        input.CurrentPassword = null;
        ClearPasswords("Details.CurrentPassword");
        return View(nameof(Index), new CustomerProfilePage(input, new()));
    }

    [HttpPost("/Account/Profile/Password")]
    public async Task<IActionResult> ChangePassword([Bind(Prefix = "Password")] CustomerPasswordForm input, CancellationToken token)
    {
        var user = await users.GetUserAsync(User);
        if (user?.CustomerId is not Guid id || await profiles.ReadAsync(id, token) is not { } details) return Forbid();
        if (ModelState.IsValid)
        {
            var result = await profiles.ChangePasswordAsync(user, input);
            if (result.Succeeded) return await SignInAgainAsync("Password updated. Sign in with your new password.");
            foreach (var error in result.Errors)
                ModelState.AddModelError(error.Code switch
                {
                    "PasswordMismatch" => "Password.CurrentPassword",
                    "ConcurrencyFailure" => "Password",
                    _ => "Password.NewPassword"
                }, error.Description);
        }
        ClearPasswords("Password.CurrentPassword", "Password.NewPassword", "Password.ConfirmPassword");
        return View(nameof(Index), new CustomerProfilePage(details, new()));
    }

    [HttpGet("/Account/Settings")]
    public async Task<IActionResult> Settings()
    {
        var user = await users.GetUserAsync(User);
        if (user?.CustomerId is null) return Forbid();
        return View(CustomerSettingsForm.FromClaims(await users.GetClaimsAsync(user)));
    }

    [HttpPost("/Account/Settings")]
    public async Task<IActionResult> SaveSettings(CustomerSettingsForm input)
    {
        var user = await users.GetUserAsync(User);
        if (user?.CustomerId is null) return Forbid();
        if (!ModelState.IsValid) return View(nameof(Settings), input);
        var current = (await users.GetClaimsAsync(user)).FirstOrDefault(claim => claim.Type == CustomerSettingsForm.DisplayClaim);
        var updated = new Claim(CustomerSettingsForm.DisplayClaim, input.ToClaimValue());
        var result = current is null ? await users.AddClaimAsync(user, updated)
            : current.Value == updated.Value ? IdentityResult.Success : await users.ReplaceClaimAsync(user, current, updated);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Could not save your settings. Please try again.");
            return View(nameof(Settings), input);
        }
        await signIn.RefreshSignInAsync(user);
        TempData["PortalMessage"] = "Website settings saved.";
        return RedirectToAction(nameof(Settings));
    }

    private void ClearPasswords(params string[] keys)
    {
        foreach (var key in keys)
            if (ModelState.ContainsKey(key)) ModelState.SetModelValue(key, null, null);
    }

    private async Task<IActionResult> SignInAgainAsync(string message)
    {
        HttpContext.Session.Clear();
        await signIn.SignOutAsync();
        TempData["PortalMessage"] = message;
        return RedirectToAction("Login", "Account", new { returnUrl = Url.Action(nameof(Index)) });
    }
}
