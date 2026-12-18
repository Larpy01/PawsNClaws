using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using PawsNClaws.Domain.Enums;
using PawsNClaws.Infastructure.Features.Inventory;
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
public sealed class PickupOrdersController(LocalDbContext db, IRetailCheckout checkout, IDataProtectionProvider protection) : Controller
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
        if (order is null) return NotFound();
        return await DetailsView(order, null, token);
    }

    private async Task<IActionResult> DetailsView(WebsiteOrderInboxItem order, RetailLineInput[]? selection, CancellationToken token)
    {
        var items = JsonSerializer.Deserialize<WebsiteOrderLine[]>(order.ItemsJson)!;
        if (order.Status == WebsiteOrderStatus.Pending && InventoryAccess.Has(User, Permissions.PosCreateSale))
        {
            var products = (await checkout.ProductsAsync(User, token)).ToList();
            // Keep unavailable products visible so staff explicitly remove them before continuing.
            foreach (var item in items.Where(item => products.All(p => p.Id != item.ProductId)))
                products.Add(new(item.ProductId, item.Name, "Unavailable", item.UnitPrice, 0));
            ViewData["Products"] = products;
            ViewData["Lines"] = selection ?? items.Select(item => new RetailLineInput
                { ProductId = item.ProductId, Quantity = item.Quantity }).ToArray();
        }
        return View(nameof(Details), new WebsitePickupPage(order, items));
    }

    [HttpPost("/RetailCheckout/Pickup/{id:guid}"), Authorize(Policy = Permissions.PosCreateSale)]
    public async Task<IActionResult> Review(Guid id, List<RetailLineInput> lines, decimal? expectedTotal, CancellationToken token)
    {
        var order = await db.WebsiteOrderInbox.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, token);
        if (order is null) return NotFound();
        var selected = lines.Where(line => line.ProductId.HasValue || line.Quantity.HasValue).ToArray();
        if (order.Status != WebsiteOrderStatus.Pending)
            ModelState.AddModelError("", "This pickup order has already been processed.");
        else if (!ModelState.IsValid || selected.Length is < 1 or > 10 ||
            selected.Any(line => line.ProductId is null || line.Quantity is null or < 1) ||
            selected.Select(line => line.ProductId).Distinct().Count() != selected.Length)
            ModelState.AddModelError("", "Choose 1 to 10 distinct products with positive whole quantities.");
        else
        {
            var products = (await checkout.ProductsAsync(User, token)).ToDictionary(product => product.Id);
            var snapshot = new List<WebsiteOrderLine>();
            foreach (var line in selected)
            {
                if (!products.TryGetValue(line.ProductId!.Value, out var product) || product.Usable < line.Quantity!.Value)
                {
                    ModelState.AddModelError("", "Remove unavailable items or reduce quantities to match usable stock.");
                    break;
                }
                snapshot.Add(new(product.Id, product.Name, line.Quantity.Value, product.Price));
            }
            if (ModelState.IsValid)
            {
                if (expectedTotal.HasValue && expectedTotal != snapshot.Sum(item => item.UnitPrice * item.Quantity))
                    ModelState.AddModelError("", "An item price changed. Review the latest prices with the customer.");
                else
                {
                    // No stock or payment changes until the cashier submits the reviewed basket.
                    var review = ReviewProtector(id).Protect(JsonSerializer.Serialize(snapshot), TimeSpan.FromMinutes(30));
                    return PaymentView(order, snapshot, review);
                }
            }
        }
        return await DetailsView(order, selected.Take(10).ToArray(), token);
    }

    private ITimeLimitedDataProtector ReviewProtector(Guid id) => protection.CreateProtector(
        "PickupPayment.v1", id.ToString("N"), User.FindFirstValue(ClaimTypes.NameIdentifier)!).ToTimeLimitedDataProtector();

    private IActionResult PaymentView(WebsiteOrderInboxItem order, IReadOnlyList<WebsiteOrderLine> lines, string review)
    {
        ViewData["Review"] = review;
        return View("~/Views/RetailCheckout/Pickup.cshtml", new WebsitePickupPage(order, lines));
    }

    [HttpPost("/RetailCheckout/Pickup/{id:guid}/Payment"), Authorize(Policy = Permissions.PosCreateSale)]
    public async Task<IActionResult> Payment(Guid id, string? review, decimal? tendered, RetailPaymentMethod paymentMethod,
        string? onlinePaymentReference, CancellationToken token)
    {
        var order = await db.WebsiteOrderInbox.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, token);
        if (order is null) return NotFound();
        WebsiteOrderLine[] lines;
        try
        {
            lines = JsonSerializer.Deserialize<WebsiteOrderLine[]>(ReviewProtector(id).Unprotect(review ?? ""))!;
        }
        catch (CryptographicException)
        {
            ModelState.AddModelError("", "The checkout review expired or is invalid. Confirm the products again.");
            return await DetailsView(order, null, token);
        }
        if (ModelState.IsValid && tendered.HasValue)
        {
            try
            {
                await checkout.CollectPickupAsync(User, id, lines, tendered.Value, paymentMethod, onlinePaymentReference, token);
                TempData["CompletedRetailSale"] = id.ToString("N");
                return RedirectToAction("Receipt", "RetailCheckout", new { id });
            }
            catch (InventoryRuleException exception) { ModelState.AddModelError("", exception.Message); }
        }
        else ModelState.AddModelError("", "Review the payment details.");
        ViewData["Tendered"] = tendered;
        ViewData["OnlinePayment"] = paymentMethod == RetailPaymentMethod.Online;
        ViewData["OnlinePaymentReference"] = onlinePaymentReference;
        return PaymentView(order, lines, review!);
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
