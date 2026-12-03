using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Web.Services;

namespace PawsNClaws.Web.Controllers;

public sealed class ShopController(StorefrontCatalog catalog) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? query, int page = 1, CancellationToken token = default)
    {
        query = query?.Trim();
        if (!ModelState.IsValid || page is < 1 or > 1000 || query?.Length > 100) return BadRequest();
        return View(await catalog.BrowseAsync(query, page, token));
    }
}
