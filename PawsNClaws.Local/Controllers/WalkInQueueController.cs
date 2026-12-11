using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Application.Features.Customers;
using PawsNClaws.Application.Features.Grooming;
using PawsNClaws.Infastructure.Features;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Local.Models;

namespace PawsNClaws.Local.Controllers;

[Authorize(Policy = Permissions.CustomerRecordsManage)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("WalkInQueue")]
public sealed class WalkInQueueController(IWalkInQueue queue, WorkspaceRecords records, ICustomerRecords customers) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken token, string? query = null, bool adding = false,
        Guid? ownerId = null, Guid? selectedPetId = null)
    {
        var term = query?.Trim() ?? "";
        if (term.Length > 100) return BadRequest();
        var owner = ownerId.HasValue ? await customers.FindAsync(ownerId.Value, token) : null;
        if (ownerId.HasValue && owner is null) return NotFound();
        var matches = await FindMatchesAsync(term, token);
        IReadOnlyList<PetLookup> pets = matches.Pets;
        if (owner is not null)
        {
            var name = $"{owner.Details.FirstName} {owner.Details.LastName}";
            pets = owner.Pets.Select(pet => new PetLookup(pet.Id, pet.Details.Name, owner.Id, name)).ToArray();
        }
        ViewData["PetQuery"] = term;
        ViewData["Pets"] = pets;
        ViewData["Customers"] = matches.Customers;
        ViewData["SelectedOwner"] = owner;
        ViewData["SelectedPet"] = pets.Any(pet => pet.Id == selectedPetId) ? selectedPetId : null;
        ViewData["ShowEntry"] = adding || owner is not null || term.Length >= 2;
        return View(await queue.BoardAsync(token));
    }

    [HttpGet("Matches")]
    public async Task<IActionResult> Matches(string? query, CancellationToken token)
    {
        var term = query?.Trim() ?? "";
        if (term.Length > 100) return BadRequest();
        return Json(await FindMatchesAsync(term, token));
    }

    private async Task<WalkInMatches> FindMatchesAsync(string term, CancellationToken token)
    {
        if (term.Length < 2) return new([], []);
        var petMatches = await records.PetsAsync(term, token);
        var customerMatches = await records.CustomersAsync(term, token);
        return new(petMatches, customerMatches.Select(customer => new WalkInCustomerMatch(customer.Name,
            Url.Action(nameof(Index), "WalkInQueue", new { ownerId = customer.Id }, null, null, "add-walk-in")!)).ToArray());
    }

    [HttpGet("Board")]
    public async Task<IActionResult> Board(CancellationToken token) =>
        PartialView("_Board", await queue.BoardAsync(token));

    [HttpPost("Add")]
    public Task<IActionResult> Add(Guid petId, CancellationToken token, string? query = null, Guid? ownerId = null,
        bool adding = false) =>
        ChangeAsync(employee => queue.AddAsync(petId, employee, token), "Pet added to the walk-in queue.",
            adding ? new { adding, ownerId, query = query?.Length <= 100 ? query : null, selectedPetId = petId } : null);

    [HttpPost("{id:guid}/Call")]
    public Task<IActionResult> Call(Guid id, Guid revision, string? reason, CancellationToken token) =>
        ChangeAsync(employee => queue.CallAsync(id, revision, employee,
            User.IsInRole(LocalRoles.Admin) || User.IsInRole(LocalRoles.Manager), reason, token), "Pet marked as called.");

    [HttpPost("{id:guid}/Cancel")]
    public Task<IActionResult> Cancel(Guid id, Guid revision, string? reason, CancellationToken token) =>
        ChangeAsync(employee => queue.CancelAsync(id, revision, employee, reason, token), "Pet removed from the queue.");

    private async Task<IActionResult> ChangeAsync(Func<Guid, Task<string?>> action, string success, object? retry = null)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var employee)) return Forbid();
        var error = ModelState.IsValid ? await action(employee) : "Review the queue entry and try again.";
        if (error is null) TempData["QueueSuccess"] = success;
        else TempData["QueueError"] = error;
        return RedirectToAction(nameof(Index), error is null ? null : retry);
    }

    private sealed record WalkInMatches(IReadOnlyList<PetLookup> Pets, IReadOnlyList<WalkInCustomerMatch> Customers);
}
