using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using PawsNClaws.Application.Features.Employees.DTOs;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Local.Models.Employees;

namespace PawsNClaws.Local.Controllers;

[Route("system-admin/employees")]
[Authorize(Policy = Permissions.TechnicalDashboardView, Roles = LocalRoles.SuperAdmin)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TechnicalEmployeesController(EmployeeManagementService employees,
    UserManager<LocalApplicationUser> users) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? search, bool adminsOnly, CancellationToken token)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var actor)) return Forbid();
        var directory = await employees.GetSystemDirectoryAsync(token);
        search = search?.Trim();
        ViewData["Search"] = search;
        ViewData["AdminsOnly"] = adminsOnly;
        return View(directory.Where(employee => employee.Id != actor &&
            (!adminsOnly || employee.Roles.Contains(LocalRoles.Admin)) &&
            (string.IsNullOrEmpty(search) ||
             $"{employee.FirstName} {employee.LastName} {employee.Email}".Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray());
    }

    [HttpGet("create")]
    public IActionResult Create() => View(new CreateEmployeeModel());

    [HttpPost("create")]
    public async Task<IActionResult> Create(CreateEmployeeModel model, CancellationToken token)
    {
        if (!ModelState.IsValid) return View(model);
        if (!Guid.TryParse(users.GetUserId(User), out var actor)) return Forbid();
        var result = await employees.CreateAsync(new CreateEmployeeRequest(
            model.FirstName, model.LastName, model.Email, model.Password, model.Role, actor), token);
        if (result.Succeeded) return Finish(result, "Employee account created.", null);
        foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error);
        return View(model);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken token)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var actor)) return Forbid();
        if (id == actor) return RedirectToAction("Technical", "Profile");
        var employee = await employees.GetByIdAsync(id, token);
        return employee is null ? NotFound() : View(employee);
    }

    [HttpPost("{id:guid}/status")]
    public async Task<IActionResult> SetStatus(Guid id, bool? isActive, CancellationToken token)
    {
        if (!ModelState.IsValid || !isActive.HasValue) return BadRequest();
        if (!Guid.TryParse(users.GetUserId(User), out var actor)) return Forbid();
        return Finish(await employees.SetActiveStatusAsync(id, actor, isActive.Value, token), "Account status updated.", id);
    }

    [HttpPost("{id:guid}/role")]
    public async Task<IActionResult> ChangeRole(Guid id, string newRole, CancellationToken token)
    {
        if (!ModelState.IsValid) return BadRequest();
        if (!Guid.TryParse(users.GetUserId(User), out var actor)) return Forbid();
        return Finish(await employees.ChangeRoleAsync(new ChangeEmployeeRoleRequest(id, actor, newRole), token), "Employee role updated.", id);
    }

    [HttpPost("{id:guid}/recovery")]
    public async Task<IActionResult> Recover(Guid id, string? replacementPassword, string? confirmation, CancellationToken token)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var actor)) return Forbid();
        if (string.IsNullOrWhiteSpace(replacementPassword) || replacementPassword.Length > 256 ||
            replacementPassword != confirmation)
            return Finish((false, ["Enter matching replacement passwords."]), "", id);
        return Finish(await employees.RecoverAccountAsync(id, actor, replacementPassword, token), "Password reset and sign-in lockout cleared.", id);
    }

    private IActionResult Finish((bool Succeeded, IReadOnlyList<string> Errors) result, string message, Guid? id)
    {
        TempData[result.Succeeded ? "TechnicalSuccess" : "TechnicalError"] = result.Succeeded
            ? message : string.Join(" ", result.Errors);
        return id.HasValue ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Index));
    }
}
