using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Application;
using PawsNClaws.Application.Features.Inventory;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.Local.Models;

namespace PawsNClaws.Local.Controllers;

[Authorize(Policy = Permissions.PosAccess)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PickupOrdersController(LocalDbContext db, IRetailCheckout checkout) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, bool history = false, CancellationToken token = default)
    {
        if (!ModelState.IsValid || page is < 1 or > 10_000) return BadRequest();
        ViewData["Page"] = page;
        ViewData["History"] = history;
        var orders = await db.WebsiteOrderInbox.AsNoTracking().Where(order => history || order.Status == WebsiteOrderStatus.Pending)
            .OrderByDescending(order => order.SubmittedAtUtc).ThenByDescending(order => order.Id)
            .Skip((page - 1) * TablePagination.PageSize).Take(TablePagination.PageSize + 1).ToListAsync(token);
        return View(orders);
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken token)
    {
        var order = await db.WebsiteOrderInbox.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, token);
        return order is null ? NotFound() : View(nameof(Details),
            new WebsitePickupPage(order, JsonSerializer.Deserialize<WebsiteOrderLine[]>(order.ItemsJson)!));
    }

    [HttpPost, Authorize(Policy = Permissions.PosCreateSale)]
    public async Task<IActionResult> Collect(Guid id, decimal? tendered, CancellationToken token)
    {
        if (ModelState.IsValid && tendered.HasValue)
        {
            try
            {
                await checkout.CollectPickupAsync(User, id, tendered.Value, token);
                return RedirectToAction("Details", "RetailCheckout", new { id });
            }
            catch (InventoryRuleException exception) { ModelState.AddModelError(string.Empty, exception.Message); }
        }
        else ModelState.AddModelError(string.Empty, "Enter the cash received.");
        return await Details(id, token);
    }

    [HttpPost, Authorize(Policy = Permissions.PosCreateSale)]
    public async Task<IActionResult> Decline(Guid id, string? note, CancellationToken token)
    {
        if (!ModelState.IsValid) return BadRequest();
        try
        {
            await checkout.DeclinePickupAsync(User, id, note, token);
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (InventoryRuleException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return await Details(id, token);
        }
    }
}
