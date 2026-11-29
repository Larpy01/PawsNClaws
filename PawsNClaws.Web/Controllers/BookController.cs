using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Web.Models;
using PawsNClaws.Web.Services;

namespace PawsNClaws.Web.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BookController(CustomerPortal portal) : Controller
{
    [HttpGet, AllowAnonymous]
    public async Task<IActionResult> Index(CancellationToken token)
    {
        if (User.Identity?.IsAuthenticated != true) return View("Guest");
        if (await portal.CustomerIdAsync(User, token) is not Guid customerId) return Forbid();
        return View(await PageAsync(customerId, new BookingForm { SubmissionId = Guid.NewGuid() }, token));
    }

    [HttpPost]
    public async Task<IActionResult> Index([Bind(Prefix = "Input")] BookingForm input, CancellationToken token)
    {
        if (await portal.CustomerIdAsync(User, token) is not Guid customerId) return Forbid();
        var page = await PageAsync(customerId, input, token);
        if (input.PreferredDate is DateOnly date && (date < page.FirstDate || date > page.LastDate))
            ModelState.AddModelError("Input.PreferredDate", "Choose a date within the next 90 days.");
        if (input.PetId is Guid id && !page.Pets.Any(pet => pet.Id == id))
            ModelState.AddModelError("Input.PetId", "Choose one of your pets.");
        if (input.SubmissionId == Guid.Empty)
            ModelState.AddModelError(string.Empty, "Open a new booking form and try again.");
        if (!ModelState.IsValid) return View(page);
        await portal.SubmitAsync(customerId, input, token);
        TempData["PortalMessage"] = "Your grooming request was saved. Your appointment is pending confirmation.";
        return RedirectToAction("Index", "Account");
    }

    private async Task<BookingPage> PageAsync(Guid customerId, BookingForm input, CancellationToken token)
    {
        // Philippine time is UTC+08:00 year-round.
        var first = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8)).AddDays(1);
        return new BookingPage(input, await portal.PetsAsync(customerId, token), first, first.AddDays(89));
    }
}
