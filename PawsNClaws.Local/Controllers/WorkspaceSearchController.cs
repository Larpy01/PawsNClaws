using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Infastructure.Features;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Local.Models;

namespace PawsNClaws.Local.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WorkspaceSearchController(WorkspaceRecords records, IAuthorizationService authorization) : Controller
{
    private sealed record Result(string Label, string Kind, string? Href);

    [HttpGet("/Workspace/Search")]
    public async Task<IActionResult> Search(string? query, CancellationToken token)
    {
        var term = query?.Trim() ?? "";
        if (term.Length is < 2 or > 100) return Json(Array.Empty<Result>());
        var results = new List<Result>();
        if ((await authorization.AuthorizeAsync(User, Permissions.CustomerRecordsManage)).Succeeded)
        {
            foreach (var item in await records.CustomersAsync(term, token))
                results.Add(new(item.Name, "Customer", Url.Action("Details", "Customers", new { id = item.Id })));
            foreach (var item in await records.PetsAsync(term, token))
                results.Add(new($"{item.Name} · {item.Owner}", "Pet", Url.Action("Details", "Customers", new { id = item.OwnerId }, null, null, $"pet-{item.Id}")));
        }
        if ((await authorization.AuthorizeAsync(User, Permissions.ProductsView)).Succeeded)
        {
            foreach (var item in await records.ProductsAsync(term, token))
                results.Add(new($"{item.Name} · {item.SKU}", "Product", Url.Action("Index", "Products", new { query = item.SKU })));
        }
        var saleTerm = term.TrimStart('#');
        if (saleTerm.Length >= 2 && (await authorization.AuthorizeAsync(User, Permissions.PosAccess)).Succeeded)
        {
            foreach (var id in await records.SalesAsync(saleTerm, token))
                results.Add(new(RetailSaleReference.Format(id), "Retail sale", Url.Action("Details", "RetailCheckout", new { id })));
        }
        return Json(results);
    }

    [HttpGet("/Workspace/Pets")]
    [Authorize(Policy = Permissions.CustomerRecordsManage)]
    public async Task<IActionResult> Pets(string? query, CancellationToken token)
    {
        var term = query?.Trim() ?? "";
        if (term.Length is < 2 or > 100) return Json(Array.Empty<PetLookup>());
        return Json(await records.PetsAsync(term, token));
    }
}
