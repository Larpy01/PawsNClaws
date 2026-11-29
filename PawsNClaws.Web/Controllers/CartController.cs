using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Web.Models;
using PawsNClaws.Web.Services;

namespace PawsNClaws.Web.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CartController(PickupOrders orders, CustomerPortal portal) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken token)
    {
        var page = await orders.CartAsync(ReadCart(), new PickupOrderForm { SubmissionId = Guid.NewGuid() }, token);
        page.Input.ExpectedTotal = page.Total;
        return View(page);
    }

    [HttpPost]
    public async Task<IActionResult> Set(Guid productId, int? quantity, bool add, CancellationToken token)
    {
        if (!ModelState.IsValid || productId == Guid.Empty || quantity is not (>= 1 and <= PickupOrders.MaxQuantity))
            return BadRequest();
        var cart = ReadCart();
        var requested = quantity.Value + (add ? cart.GetValueOrDefault(productId) : 0);
        var item = (await orders.CartAsync(new() { [productId] = requested }, new(), token)).Items.Single();
        if (item.Available < requested || requested > PickupOrders.MaxQuantity ||
            (!cart.ContainsKey(productId) && cart.Count >= PickupOrders.MaxProducts))
        {
            TempData["PortalMessage"] = "Choose an available quantity and keep the cart to ten different products.";
            return RedirectToAction(nameof(Index));
        }
        cart[productId] = requested;
        SaveCart(cart);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult Remove(Guid productId)
    {
        if (!ModelState.IsValid || productId == Guid.Empty) return BadRequest();
        var cart = ReadCart();
        cart.Remove(productId);
        SaveCart(cart);
        return RedirectToAction(nameof(Index));
    }

    private void SaveCart(Dictionary<Guid, int> cart) =>
        HttpContext.Session.SetString(PickupOrders.CartKey, JsonSerializer.Serialize(cart));

    [Authorize, HttpPost]
    public async Task<IActionResult> Checkout([Bind(Prefix = "Input")] PickupOrderForm input, CancellationToken token)
    {
        if (await portal.CustomerIdAsync(User, token) is not Guid customerId) return Forbid();
        var cart = ReadCart();
        if (input.SubmissionId == Guid.Empty) return BadRequest();
        if (ModelState.IsValid)
        {
            var result = await orders.SubmitAsync(customerId, cart, input, token);
            if (result.Id.HasValue)
            {
                HttpContext.Session.Remove(PickupOrders.CartKey);
                return RedirectToAction(nameof(Order), new { id = result.Id.Value });
            }
            ModelState.AddModelError(string.Empty, result.Error!);
        }
        var page = await orders.CartAsync(cart, input, token);
        page.Input.ExpectedTotal = page.Total;
        ModelState.Remove("Input.ExpectedTotal");
        return View(nameof(Index), page);
    }

    [Authorize, HttpGet]
    public async Task<IActionResult> Order(Guid id, CancellationToken token)
    {
        if (await portal.CustomerIdAsync(User, token) is not Guid customerId) return Forbid();
        var order = await orders.FindAsync(customerId, id, token);
        return order is null ? NotFound() :
            View(new PickupOrderPage(order, JsonSerializer.Deserialize<WebsiteOrderLine[]>(order.ItemsJson)!));
    }

    private Dictionary<Guid, int> ReadCart() =>
        HttpContext.Session.GetString(PickupOrders.CartKey) is { } json
            ? JsonSerializer.Deserialize<Dictionary<Guid, int>>(json) ?? [] : [];
}
