using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Local.Models.Authentication;

namespace PawsNClaws.Local.Controllers;

[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProfileController(
    UserManager<LocalApplicationUser> users, AccountProfileService profile) : Controller
{
    [HttpGet("/Profile")]
    [Authorize]
    public Task<IActionResult> Index() => ShowAsync(false);

    [HttpGet("/system-admin/profile")]
    [Authorize(Policy = Permissions.TechnicalDashboardView)]
    public Task<IActionResult> Technical() => ShowAsync(true);

    [HttpPost("/Profile/Details")]
    [Authorize]
    public Task<IActionResult> SaveDetails([Bind(Prefix = "Details")] ProfileDetailsInput input) =>
        SaveDetailsAsync(input, false);

    [HttpPost("/system-admin/profile/details")]
    [Authorize(Policy = Permissions.TechnicalDashboardView)]
    public Task<IActionResult> SaveTechnicalDetails([Bind(Prefix = "Details")] ProfileDetailsInput input) =>
        SaveDetailsAsync(input, true);

    [HttpPost("/Profile/Password")]
    [Authorize]
    public Task<IActionResult> ChangePassword([Bind(Prefix = "Password")] ProfilePasswordInput input) =>
        ChangePasswordAsync(input, false);

    [HttpPost("/system-admin/profile/password")]
    [Authorize(Policy = Permissions.TechnicalDashboardView)]
    public Task<IActionResult> ChangeTechnicalPassword([Bind(Prefix = "Password")] ProfilePasswordInput input) =>
        ChangePasswordAsync(input, true);

    private async Task<IActionResult> ShowAsync(bool technical)
    {
        var user = await users.GetUserAsync(User);
        return user is { IsActive: true } ? ProfileView(user, technical) : Challenge(Scheme(technical));
    }

    private async Task<IActionResult> SaveDetailsAsync(ProfileDetailsInput input, bool technical)
    {
        var user = await users.GetUserAsync(User);
        if (user is not { IsActive: true }) return Challenge(Scheme(technical));

        if (ModelState.IsValid)
        {
            var (result, emailChanged) = await profile.SaveDetailsAsync(
                user, input.FirstName, input.LastName, input.Email, input.CurrentPassword);
            if (result.Succeeded)
            {
                if (emailChanged)
                    return await SignInAgainAsync(technical, "Email updated. Sign in with your new email address.");

                TempData["ProfileSuccess"] = "Profile details saved.";
                return RedirectToAction(technical ? nameof(Technical) : nameof(Index));
            }

            foreach (var error in result.Errors)
            {
                var field = error.Code switch
                {
                    "PasswordMismatch" or "LockedOut" => "Details.CurrentPassword",
                    "DuplicateUserName" or "DuplicateEmail" or "InvalidUserName" or "InvalidEmail" => "Details.Email",
                    _ => "Details"
                };
                ModelState.AddModelError(field, error.Description);
            }
        }

        input.CurrentPassword = null;
        return ProfileView(user, technical, input);
    }

    private async Task<IActionResult> ChangePasswordAsync(ProfilePasswordInput input, bool technical)
    {
        var user = await users.GetUserAsync(User);
        if (user is not { IsActive: true }) return Challenge(Scheme(technical));

        if (ModelState.IsValid)
        {
            var result = await profile.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
            if (result.Succeeded)
                return await SignInAgainAsync(technical, "Password updated. Sign in with your new password.");

            foreach (var error in result.Errors)
            {
                var field = error.Code switch
                {
                    "PasswordMismatch" or "LockedOut" => "Password.CurrentPassword",
                    "ConcurrencyFailure" => "Password",
                    _ => "Password.NewPassword"
                };
                ModelState.AddModelError(field, error.Description);
            }
        }

        return ProfileView(user, technical);
    }

    private ViewResult ProfileView(LocalApplicationUser user, bool technical, ProfileDetailsInput? details = null) =>
        View("Index", new AccountProfile(details ?? new ProfileDetailsInput
        {
            FirstName = user.FirstName,
            LastName = user.LastName,
            Email = user.Email ?? ""
        }, new ProfilePasswordInput(), technical));

    private async Task<IActionResult> SignInAgainAsync(bool technical, string message)
    {
        await HttpContext.SignOutAsync(Scheme(technical));
        TempData["ProfileSignInMessage"] = message;
        return RedirectToAction("Login", technical ? "TechnicalAccount" : "Account");
    }

    private static string Scheme(bool technical) =>
        technical ? TechnicalAccountController.Scheme : IdentityConstants.ApplicationScheme;
}
