using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Web.Models;

namespace PawsNClaws.Web.Services;

public sealed class PickupOrders(CloudDbContext db)
{
    public const int MaxQuantity = 99;
    public const int MaxProducts = 10;
    internal const string CartKey = "PickupCart";

    public async Task<CartPage> CartAsync(Dictionary<Guid, int> cart, PickupOrderForm input, CancellationToken token)
    {
        var ids = cart.Keys.ToArray();
        var products = await db.WebsiteProducts.AsNoTracking().Where(product => ids.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, token);
        var lines = cart.Select(entry => products.TryGetValue(entry.Key, out var product)
                ? new CartLine(entry.Key, product.Name, entry.Value, product.Price, product.AvailableQuantity)
                : new CartLine(entry.Key, "Unlisted product", entry.Value, 0, 0))
            .OrderBy(line => line.Name).ThenBy(line => line.ProductId).ToArray();
        return new CartPage(lines, input);
    }

    public async Task<(Guid? Id, string? Error, bool Created)> SubmitAsync(Guid customerId, Dictionary<Guid, int> cart,
        PickupOrderReview review, CancellationToken token)
    {
        var id = CustomerPortal.SubmissionKey(customerId, review.SubmissionId);
        if (await ExistsAsync(id, customerId, token)) return (id, null, false);
        if (cart.Count == 0) return (null, "Your cart changed after review. Add products and review the order again.", false);
        var page = await CartAsync(cart, new(), token);
        if (!page.CanOrder) return (null, "Remove unavailable products or reduce their quantities before ordering.", false);
        var lines = page.OrderLines();
        if (review.Total != page.Total || !review.Items.SequenceEqual(lines))
            return (null, "Your cart or prices changed. Review the updated order before placing it.", false);
        var order = new WebsiteOrder
        {
            Id = id, CustomerId = customerId, Phone = review.Phone, Total = page.Total,
            ItemsJson = JsonSerializer.Serialize(lines), SubmittedAtUtc = DateTime.UtcNow
        };
        db.WebsiteOrders.Add(order);
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException exception) when (exception.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            db.Entry(order).State = EntityState.Detached;
            if (!await ExistsAsync(id, customerId, token)) throw;
            return (id, null, false);
        }
        return (id, null, true);
    }

    public Task<WebsiteOrder?> FindAsync(Guid customerId, Guid id, CancellationToken token) =>
        db.WebsiteOrders.AsNoTracking().SingleOrDefaultAsync(order => order.Id == id && order.CustomerId == customerId, token);

    private Task<bool> ExistsAsync(Guid id, Guid customerId, CancellationToken token) =>
        db.WebsiteOrders.AnyAsync(order => order.Id == id && order.CustomerId == customerId, token);
}
