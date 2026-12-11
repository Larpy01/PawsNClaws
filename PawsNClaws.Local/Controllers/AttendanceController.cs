using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.Local.Models;

namespace PawsNClaws.Local.Controllers;

[Authorize(Roles = LocalRoles.Admin + "," + LocalRoles.Manager)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("Attendance")]
public sealed class AttendanceController(LocalDbContext db) : Controller
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool Admin => User.IsInRole(LocalRoles.Admin);
    private IQueryable<Guid> Members(string role) =>
        from entry in db.UserRoles join item in db.Roles on entry.RoleId equals item.Id
        where item.Name == role select entry.UserId;

    private IQueryable<LocalApplicationUser> Staff() =>
        db.Users.Where(user => user.IsActive && !Members(LocalRoles.SuperAdmin).Contains(user.Id));

    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? date, CancellationToken token)
    {
        if (!ModelState.IsValid || date < new DateOnly(2025, 1, 1) || date > PhilippineDateTime.Today) return BadRequest();
        var selected = date ?? PhilippineDateTime.Today;
        var admins = Members(LocalRoles.Admin);
        var staff = await Staff().OrderBy(user => user.LastName).ThenBy(user => user.FirstName).ThenBy(user => user.Id)
            .Select(user => new { user.Id, Name = user.FirstName + " " + user.LastName, Admin = admins.Contains(user.Id) })
            .ToListAsync(token);
        var attendance = await db.Set<EmployeeAttendance>().AsNoTracking().Where(row => row.Date == selected)
            .ToDictionaryAsync(row => row.EmployeeId, token);
        ViewData["Date"] = selected;
        return View(staff.Select(user => new AttendanceRow(user.Id, user.Name, Admin || user.Id != Actor && !user.Admin,
            attendance.GetValueOrDefault(user.Id))).ToArray());
    }

    [HttpPost("record")]
    public async Task<IActionResult> Record(Guid employeeId, DateOnly date, AttendanceStatus status, Guid? revision,
        CancellationToken token)
    {
        if (!ModelState.IsValid || !Enum.IsDefined(status) || date < new DateOnly(2025, 1, 1) || date > PhilippineDateTime.Today)
            return BadRequest();
        if (!await Staff().AnyAsync(user => user.Id == employeeId, token) || !Admin &&
            (employeeId == Actor || await Members(LocalRoles.Admin).AnyAsync(id => id == employeeId, token))) return Forbid();
        var row = await db.Set<EmployeeAttendance>().FindAsync([employeeId, date], token);
        if (row?.Revision != revision) return ReturnToDay(date, "Attendance has changed. Review the latest value.");
        if (row is null) db.Add(row = new EmployeeAttendance { Date = date, EmployeeId = employeeId });
        row.Status = status;
        row.RecordedBy = Actor;
        row.RecordedAtUtc = DateTime.UtcNow;
        row.Revision = Guid.NewGuid();
        return await SaveAsync(date, "Attendance recorded.", token);
    }

    [HttpPost("rate"), Authorize(Roles = LocalRoles.Admin)]
    public async Task<IActionResult> Rate(Guid employeeId, DateOnly date, decimal salary, Guid? revision, CancellationToken token)
    {
        if (!ModelState.IsValid || date < new DateOnly(2025, 1, 1) || date > PhilippineDateTime.Today ||
            salary is < 0.01m or > 999999999m || salary != decimal.Round(salary, 2)) return BadRequest();
        if (!await Staff().AnyAsync(user => user.Id == employeeId, token)) return NotFound();
        var month = new DateOnly(date.Year, date.Month, 1);
        var row = await db.Set<EmployeePayRate>().FindAsync([employeeId, month], token);
        if (row?.Revision != revision) return ReturnToDay(date, "The pay rate has changed. Review the latest value.");
        if (row is null)
        {
            var previous = await db.Set<EmployeePayRate>().AsNoTracking()
                .Where(rate => rate.EmployeeId == employeeId && rate.EffectiveMonth < month)
                .OrderByDescending(rate => rate.EffectiveMonth).FirstOrDefaultAsync(token);
            db.Add(row = new EmployeePayRate
            {
                EmployeeId = employeeId, EffectiveMonth = month, PayGrade = previous?.PayGrade,
                SssApplies = previous?.SssApplies ?? true, PhilHealthApplies = previous?.PhilHealthApplies ?? true,
                PagIbigApplies = previous?.PagIbigApplies ?? true
            });
        }
        row.MonthlySalary = salary;
        row.RecordedBy = Actor;
        row.RecordedAtUtc = DateTime.UtcNow;
        row.Revision = Guid.NewGuid();
        db.EmployeeAuditLogs.Add(new EmployeeAuditLog
        {
            ActorUserId = Actor, TargetUserId = employeeId, Action = "Employee.PayRateSaved",
            NewValue = month.ToString("yyyy-MM", CultureInfo.InvariantCulture)
        });
        return await SaveAsync(date, "Monthly pay rate saved.", token);
    }

    private async Task<IActionResult> SaveAsync(DateOnly date, string message, CancellationToken token)
    {
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return ReturnToDay(date, "Another user changed this record. Review the latest value."); }
        catch (DbUpdateException error) when (error.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            return ReturnToDay(date, "Another user added this record. Review the latest value.");
        }
        return ReturnToDay(date, message, false);
    }

    private IActionResult ReturnToDay(DateOnly date, string message, bool error = true)
    {
        TempData[error ? "AttendanceError" : "AttendanceSuccess"] = message;
        return RedirectToAction(nameof(Index), new { date = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
    }
}

public sealed record AttendanceRow(Guid EmployeeId, string Name, bool CanRecord, EmployeeAttendance? Attendance);
