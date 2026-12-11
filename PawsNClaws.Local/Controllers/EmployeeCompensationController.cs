using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Application;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.Local.Models;
using PawsNClaws.Local.Models.Employees;

namespace PawsNClaws.Local.Controllers;

[Authorize(Roles = LocalRoles.Admin, Policy = Permissions.UsersView)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("Employees/Compensation")]
public sealed class EmployeeCompensationController(LocalDbContext db) : Controller
{
    private IQueryable<LocalApplicationUser> Staff()
    {
        var technical = from membership in db.UserRoles
                        join role in db.Roles on membership.RoleId equals role.Id
                        where role.Name == LocalRoles.SuperAdmin
                        select membership.UserId;
        return db.Users.AsNoTracking().Where(user => user.IsActive && !technical.Contains(user.Id));
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? month, int page = 1, CancellationToken token = default)
    {
        var today = PhilippineDateTime.Today;
        var selected = new DateOnly(today.Year, today.Month, 1);
        if (!ModelState.IsValid || page is < 1 or > 10_000 || (month is not null && !TryGetMonth(month, out selected))) return BadRequest();

        var staff = Staff();
        var total = await staff.CountAsync(token);
        var pages = Math.Max(1, (total + TablePagination.PageSize - 1) / TablePagination.PageSize);
        page = Math.Min(page, pages);
        var rows = await staff.OrderBy(user => user.LastName).ThenBy(user => user.FirstName).ThenBy(user => user.Id)
            .Skip((page - 1) * TablePagination.PageSize).Take(TablePagination.PageSize)
            .Select(user => new EmployeeCompensationRow(user.Id, user.FirstName + " " + user.LastName,
                db.Set<EmployeePayRate>().AsNoTracking()
                    .Where(rate => rate.EmployeeId == user.Id && rate.EffectiveMonth <= selected)
                    .OrderByDescending(rate => rate.EffectiveMonth).FirstOrDefault()))
            .ToListAsync(token);
        return View(new EmployeeCompensationPage(selected, page, pages, rows));
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(EmployeeCompensationInput input, int page, CancellationToken token)
    {
        if (!ModelState.IsValid || !TryGetMonth(input.Month, out var month) || string.IsNullOrWhiteSpace(input.PayGrade)
            || input.MonthlySalary != decimal.Round(input.MonthlySalary, 2)) return BadRequest();
        if (!await Staff().AnyAsync(user => user.Id == input.EmployeeId, token)) return NotFound();
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Challenge();

        var rate = await db.Set<EmployeePayRate>().FindAsync([input.EmployeeId, month], token);
        if (rate?.Revision != input.Revision) return Finish(input.Month, page, "Compensation changed. Review the latest saved values.");
        if (rate is null) db.Add(rate = new EmployeePayRate { EmployeeId = input.EmployeeId, EffectiveMonth = month });
        rate.PayGrade = input.PayGrade.Trim();
        rate.MonthlySalary = input.MonthlySalary;
        rate.SssApplies = input.SssApplies;
        rate.PhilHealthApplies = input.PhilHealthApplies;
        rate.PagIbigApplies = input.PagIbigApplies;
        rate.RecordedBy = actor;
        rate.RecordedAtUtc = DateTime.UtcNow;
        rate.Revision = Guid.NewGuid();
        db.EmployeeAuditLogs.Add(new EmployeeAuditLog
        {
            ActorUserId = actor,
            TargetUserId = input.EmployeeId,
            Action = "Employee.CompensationSaved",
            NewValue = month.ToString("yyyy-MM", CultureInfo.InvariantCulture)
        });

        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException)
        {
            return Finish(input.Month, page, "Compensation changed. Review the latest saved values.");
        }
        catch (DbUpdateException error) when (error.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            return Finish(input.Month, page, "Compensation changed. Review the latest saved values.");
        }
        return Finish(input.Month, page);
    }

    private static bool TryGetMonth(string? value, out DateOnly month) =>
        DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out month)
        && month >= new DateOnly(2025, 1, 1) && month <= PhilippineDateTime.Today;

    private IActionResult Finish(string? month, int page, string? error = null)
    {
        TempData[error is null ? "CompensationSuccess" : "CompensationError"] = error ?? "Compensation and contribution settings saved.";
        return RedirectToAction(nameof(Index), new { month, page = Math.Clamp(page, 1, 10_000) });
    }
}
