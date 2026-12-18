using PetBreeds = PawsNClaws.Application.Features.Customers.PetBreeds;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Infastructure.Identity.Cloud;
using PawsNClaws.Web.Models;
using PawsNClaws.Web.Services;
using DuplicateProfileException = PawsNClaws.Application.Features.Customers.DuplicateProfileException;

namespace PawsNClaws.Web.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountController(CustomerPortal portal, SignInManager<CloudApplicationUser> signIn) : Controller
{
    [HttpGet, AllowAnonymous]
    public IActionResult Login(string? returnUrl)
    {
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        return View(new LoginForm());
    }

    [HttpPost, AllowAnonymous]
    public async Task<IActionResult> Login(LoginForm input, string? returnUrl)
    {
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        if (!ModelState.IsValid) return View(input);
        var result = await signIn.PasswordSignInAsync(input.Email.Trim(), input.Password, false, lockoutOnFailure: true);
        if (result.Succeeded)
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Index));
        ModelState.AddModelError(string.Empty, "Sign-in failed. Check your email and password, or try again later.");
        return View(input);
    }

    [HttpGet, AllowAnonymous]
    public IActionResult Register(string? returnUrl)
    {
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        return View(new RegisterForm());
    }

    [HttpPost, AllowAnonymous]
    public async Task<IActionResult> Register(RegisterForm input, string? returnUrl)
    {
        returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid) return View(input);
        var result = await portal.RegisterAsync(input, HttpContext.RequestAborted);
        if (result.Succeeded)
        {
            TempData["PortalMessage"] = "Your account was created. Sign in to add your pet.";
            return RedirectToAction(nameof(Login), new { returnUrl });
        }
        var messages = result.Errors.Select(error => error.Code is "DuplicateEmail" or "DuplicateUserName"
            ? "This email cannot be used to create an account. If you already registered, sign in."
            : error.Description);
        foreach (var message in messages.Distinct(StringComparer.Ordinal))
            ModelState.AddModelError(string.Empty, message);
        return View(input);
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken token) =>
        await portal.CustomerIdAsync(User, token) is Guid customerId
            ? View(await portal.GetPageAsync(customerId, token)) : Forbid();

    [HttpGet]
    public async Task<IActionResult> Pet(Guid? id, CancellationToken token)
    {
        if (await portal.CustomerIdAsync(User, token) is not Guid customerId) return Forbid();
        ViewData["PetId"] = id;
        if (!id.HasValue) return View(new PetForm());
        var pet = await portal.FindPetAsync(customerId, id.Value, token);
        ViewData["RecordedPet"] = pet;
        return pet is null ? NotFound() : View(new PetForm { Name = pet.Name, Species = pet.Species, Breed = pet.Breed });
    }

    [HttpPost]
    public async Task<IActionResult> Pet([FromRoute] Guid? id, PetForm input, CancellationToken token)
    {
        if (await portal.CustomerIdAsync(User, token) is not Guid customerId) return Forbid();
        ViewData["PetId"] = id;
        var recorded = id.HasValue ? await portal.FindPetAsync(customerId, id.Value, token) : null;
        if (id.HasValue && recorded is null) return NotFound();
        ViewData["RecordedPet"] = recorded;
        if (!PetBreeds.IsChoice(input.Species, input.Breed) &&
            (recorded is null || recorded.Species != input.Species || recorded.Breed != input.Breed))
            ModelState.AddModelError(nameof(PetForm.Breed), "Choose a breed for the selected species.");
        if (!ModelState.IsValid) return View(input);
        try
        {
            return await portal.SavePetAsync(customerId, id, input, token) ? RedirectToAction(nameof(Index)) : NotFound();
        }
        catch (DuplicateProfileException)
        {
            ModelState.AddModelError(nameof(PetForm.Name), "You already have a pet with that name.");
            return View(input);
        }
    }

    [HttpPost]
    public async Task<IActionResult> ShopProfile([Bind(Prefix = "ShopProfile")] ShopProfileForm input, CancellationToken token)
    {
        if (await portal.CustomerIdAsync(User, token) is not Guid customerId) return Forbid();
        if (ModelState.IsValid && await portal.SaveShopProfileAsync(customerId, input, token))
        {
            TempData["PortalMessage"] = "Shop profile preferences saved.";
            return RedirectToAction(nameof(Index));
        }
        if (ModelState.IsValid)
            ModelState.AddModelError("ShopProfile", "This profile changed or has a deletion request. Reload your account before trying again.");
        return View(nameof(Index), await portal.GetPageAsync(customerId, token));
    }

    [HttpPost]
    public async Task<IActionResult> RequestDataDeletion(CancellationToken token)
    {
        if (await portal.CustomerIdAsync(User, token) is not Guid customerId) return Forbid();
        await portal.RequestDataDeletionAsync(customerId, token);
        TempData["PortalMessage"] = "Your data deletion request is recorded for review.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public IActionResult ConfirmSignOut(bool fromSettings) => View(fromSettings);

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        HttpContext.Session.Clear();
        await signIn.SignOutAsync();
        TempData["PortalMessage"] = "You signed out.";
        return RedirectToAction("Index", "Home");
    }
}
