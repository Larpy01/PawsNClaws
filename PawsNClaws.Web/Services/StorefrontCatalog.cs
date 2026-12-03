using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Web.Models;

namespace PawsNClaws.Web.Services;

public sealed class StorefrontCatalog(CloudDbContext db, IMemoryCache cache)
{
    private const int PageSize = 12;
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(15);

    public async Task<IReadOnlyList<WebsiteProduct>> FeaturedAsync(CancellationToken token) =>
        (await cache.GetOrCreateAsync((typeof(StorefrontCatalog), 0), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheLifetime;
            return await OrderedProducts(db.WebsiteProducts.AsNoTracking().Where(product => product.AvailableQuantity > 0))
                .Take(3).ToListAsync(token);
        }))!;

    public async Task<ShopPage> BrowseAsync(string? query, int page, CancellationToken token)
    {
        if (!string.IsNullOrEmpty(query) || page > 3)
            return await ReadPageAsync(query, page, token);

        return (await cache.GetOrCreateAsync((typeof(StorefrontCatalog), page), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheLifetime;
            return await ReadPageAsync(null, page, token);
        }))!;
    }

    private async Task<ShopPage> ReadPageAsync(string? query, int page, CancellationToken token)
    {
        var products = db.WebsiteProducts.AsNoTracking();
        if (!string.IsNullOrEmpty(query))
            products = products.Where(product => product.Name.Contains(query) || (product.Category != null && product.Category.Contains(query)));
        var items = await OrderedProducts(products).Skip((page - 1) * PageSize).Take(PageSize + 1).ToListAsync(token);
        return new ShopPage(query, items.Take(PageSize).ToArray(), page, items.Count > PageSize);
    }

    private static IOrderedQueryable<WebsiteProduct> OrderedProducts(IQueryable<WebsiteProduct> products) =>
        products.OrderBy(product => product.Name).ThenBy(product => product.Id);
}
