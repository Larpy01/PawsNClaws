using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Web.Models;

namespace PawsNClaws.Web.Controllers;

public sealed class ShopController(CloudDbContext db) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? query, int page = 1, CancellationToken token = default)
    {
        const int pageSize = 12;
        query = query?.Trim();
        if (!ModelState.IsValid || page is < 1 or > 1000 || query?.Length > 100) return BadRequest();
        var products = db.WebsiteProducts.AsNoTracking();
        if (!string.IsNullOrEmpty(query))
            products = products.Where(product => product.Name.Contains(query) || (product.Category != null && product.Category.Contains(query)));
        var items = await products.OrderBy(product => product.Name).ThenBy(product => product.Id)
            .Skip((page - 1) * pageSize).Take(pageSize + 1).ToListAsync(token);
        return View(new ShopPage(query, items.Take(pageSize).ToArray(), page, items.Count > pageSize));
    }
}
