using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Web.Services;

namespace PawsNClaws.Web.Controllers;

[Authorize]
[Route("Account/booking-notifications")]
public sealed class BookingNotificationsController(
    CustomerPortal portal, CloudDbContext database, BookingPushIdentity identity, TimeProvider clock) : Controller
{
    [HttpPost("enable")]
    public async Task<IActionResult> Enable(CancellationToken cancellationToken)
    {
        if (!identity.CanEnroll(Request)) return NotFound();
        var customer = await FindCustomerAsync(cancellationToken);
        if (customer is null || customer.DataDeletionRequestedAtUtc.HasValue) return Forbid();

        var jwt = identity.Create(customer.Id);
        customer.BookingPushEnabledAtUtc ??= clock.GetUtcNow().UtcDateTime;
        await database.SaveChangesAsync(cancellationToken);
        return Json(new { externalId = customer.Id.ToString("N"), token = jwt });
    }

    [HttpPost("identity")]
    public async Task<IActionResult> Identity(CancellationToken cancellationToken)
    {
        if (!identity.CanEnroll(Request)) return NotFound();
        var customer = await FindCustomerAsync(cancellationToken);
        if (customer is null || customer.DataDeletionRequestedAtUtc.HasValue ||
            !customer.BookingPushEnabledAtUtc.HasValue) return Forbid();

        return Json(new { externalId = customer.Id.ToString("N"), token = identity.Create(customer.Id) });
    }

    [HttpPost("disable")]
    public async Task<IActionResult> Disable([FromForm] bool background, CancellationToken cancellationToken)
    {
        var customer = await FindCustomerAsync(cancellationToken);
        if (customer is null) return Forbid();

        customer.BookingPushEnabledAtUtc = null;
        await database.SaveChangesAsync(cancellationToken);
        if (background) return NoContent();

        TempData["PortalMessage"] = "Booking notifications turned off for your account.";
        return RedirectToAction("Index", "Account", fragment: "booking-notifications");
    }

    private async Task<Customer?> FindCustomerAsync(CancellationToken cancellationToken) =>
        await portal.CustomerIdAsync(User, cancellationToken) is Guid customerId
            ? await database.Customers.SingleOrDefaultAsync(c => c.Id == customerId, cancellationToken)
            : null;
}
