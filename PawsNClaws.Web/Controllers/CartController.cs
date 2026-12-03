using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Web.Models;
using PawsNClaws.Web.Services;

namespace PawsNClaws.Web.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CartController(PickupOrders orders, CustomerPortal portal, IDataProtectionProvider protection) : Controller
{
    private ITimeLimitedDataProtector OrderReviewProtector(Guid customerId) =>
        protection.CreateProtector("PawsNClaws.Web.PickupOrderReview.v1", customerId.ToString()).ToTimeLimitedDataProtector();

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken token)
    {
        var page = await orders.CartAsync(ReadCart(), new PickupOrderForm { SubmissionId = Guid.NewGuid() }, token);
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
    public async Task<IActionResult> Review([Bind(Prefix = "Input")] PickupOrderForm input, CancellationToken token)
    {
        if (await portal.CustomerIdAsync(User, token) is not Guid customerId) return Forbid();
        if (input.SubmissionId == Guid.Empty) return BadRequest();
        var page = await orders.CartAsync(ReadCart(), input, token);
        if (ModelState.IsValid && page.CanOrder)
        {
            var review = new PickupOrderReview(input.SubmissionId, input.Phone, page.Total, page.OrderLines());
            var confirmation = OrderReviewProtector(customerId).Protect(JsonSerializer.Serialize(review), TimeSpan.FromHours(1));
            return View(new PickupOrderReviewPage(review, confirmation));
        }
        if (!page.CanOrder)
            ModelState.AddModelError(string.Empty, "Update or remove unavailable items before ordering.");
        return View(nameof(Index), page);
    }

    [Authorize, HttpPost]
    public async Task<IActionResult> Checkout(string? confirmation, CancellationToken token)
    {
        if (await portal.CustomerIdAsync(User, token) is not Guid customerId) return Forbid();
        PickupOrderReview? review = null;
        if (confirmation is { Length: > 0 and <= 32768 })
        {
            try
            {
                review = JsonSerializer.Deserialize<PickupOrderReview>(OrderReviewProtector(customerId).Unprotect(confirmation));
            }
            catch (CryptographicException)
            {
                // Expired or unrecognized confirmation. The cart can be reviewed again.
            }
        }
        if (review is null)
        {
            TempData["PortalMessage"] = "Review your cart before placing the order.";
            return RedirectToAction(nameof(Index));
        }
        var cart = ReadCart();
        var result = await orders.SubmitAsync(customerId, cart, review, token);
        if (result.Id.HasValue)
        {
            if (result.Created)
                HttpContext.Session.Remove(PickupOrders.CartKey);
            return RedirectToAction(nameof(Order), new { id = result.Id.Value });
        }
        ModelState.AddModelError(string.Empty, result.Error!);
        return View(nameof(Index), await orders.CartAsync(cart, new PickupOrderForm
        {
            SubmissionId = review.SubmissionId, Phone = review.Phone
        }, token));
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
