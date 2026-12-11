using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Application;
using PawsNClaws.Application.Features.Payroll;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Infastructure.Features.Payroll;

public sealed class PayrollService(LocalDbContext db) : IPayrollService
{
    public async Task<IReadOnlyList<PayrollEmployee>> EmployeesAsync(ClaimsPrincipal actor, CancellationToken token) =>
        await EligibleEmployees(actor).OrderBy(user => user.LastName).ThenBy(user => user.FirstName).ThenBy(user => user.Id)
            .Select(user => new PayrollEmployee(user.Id, user.FirstName + " " + user.LastName)).ToListAsync(token);

    public async Task<IReadOnlyList<PayrollRow>> ListAsync(ClaimsPrincipal actor, int page, CancellationToken token) =>
        await VisibleEntries(actor).AsNoTracking().OrderByDescending(item => item.Month).ThenByDescending(item => item.Cutoff).ThenBy(item => item.EmployeeName)
            .ThenBy(item => item.Id).Skip((Math.Clamp(page, 1, 10_000) - 1) * TablePagination.PageSize)
            .Take(TablePagination.PageSize + 1).Select(item => new PayrollRow(item.Id, item.EmployeeName, item.Month, item.Cutoff, item.Status))
            .ToListAsync(token);

    public async Task<PayrollDetails?> FindAsync(ClaimsPrincipal actor, Guid id, CancellationToken token)
    {
        var entry = await VisibleEntries(actor).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, token);
        return entry is null ? null : new(entry, ReadSnapshot(entry));
    }

    public async Task<PayrollEmployeeInputs> EmployeeInputsAsync(ClaimsPrincipal actor, Guid employeeId, string? month, int cutoff,
        CancellationToken token)
    {
        if (cutoff is < 1 or > 2 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) || date < new DateOnly(2025, 1, 1)
                || date > DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8)))
            return Unavailable("Choose a valid payroll month and cutoff.");
        if (!await EligibleEmployees(actor).AnyAsync(user => user.Id == employeeId, token))
            return Unavailable("Choose an employee you are allowed to prepare payroll for.");

        var start = cutoff == 1 ? date : date.AddDays(15);
        var end = cutoff == 1 ? date.AddDays(14) : date.AddDays(DateTime.DaysInMonth(date.Year, date.Month) - 1);
        var days = await db.Set<EmployeeAttendance>().Where(row => row.EmployeeId == employeeId &&
            row.Date >= start && row.Date <= end).Select(row => row.Status).ToListAsync(token);
        var missing = end.DayNumber - start.DayNumber + 1 - days.Count;
        var worked = days.Count(status => status == AttendanceStatus.Worked);
        var absent = days.Count(status => status == AttendanceStatus.Absent);
        var compensation = await db.Set<EmployeePayRate>().AsNoTracking()
            .Where(rate => rate.EmployeeId == employeeId && rate.EffectiveMonth <= date)
            .OrderByDescending(rate => rate.EffectiveMonth).FirstOrDefaultAsync(token);
        var attendanceError = missing > 0
            ? $"Attendance is missing for {missing} day(s). Record worked, absent, or day off for each date."
            : null;
        const string missingCompensation = "An Admin needs to set compensation for this employee and pay period.";
        return new(worked, absent, compensation?.MonthlySalary ?? 0, attendanceError ?? (compensation is null ? missingCompensation : null))
        {
            CompensationError = compensation is null ? missingCompensation : null,
            PayGrade = compensation?.PayGrade,
            SssApplies = compensation?.SssApplies ?? true,
            PhilHealthApplies = compensation?.PhilHealthApplies ?? true,
            PagIbigApplies = compensation?.PagIbigApplies ?? true
        };
    }

    private static PayrollEmployeeInputs Unavailable(string message) => new(0, 0, 0, message) { CompensationError = message };

    public async Task<PayrollResult> SubmitAsync(ClaimsPrincipal actor, Guid? id, Guid? revision,
        PayrollInput input, CancellationToken token)
    {
        var actorId = ActorId(actor);
        var admin = actor.IsInRole(LocalRoles.Admin);
        var recorded = await EmployeeInputsAsync(actor, input.EmployeeId.GetValueOrDefault(), input.Month, input.Cutoff, token);
        var inputError = input.UseEmployeeRecords ? recorded.Error : recorded.CompensationError;
        if (inputError is not null) return PayrollResult.Failed(inputError);
        recorded.ApplyTo(input);
        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(input, new ValidationContext(input), errors, validateAllProperties: true))
            return PayrollResult.Failed(errors[0].ErrorMessage ?? "Review the payroll details.");
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        if (!DateOnly.TryParseExact(input.Month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var month) || month < new DateOnly(2025, 1, 1) || month > today)
            return PayrollResult.Failed("Choose a payroll month from January 2025 through the current month.");

        var employee = await EligibleEmployees(actor).SingleOrDefaultAsync(user => user.Id == input.EmployeeId, token);
        if (employee is null) return PayrollResult.Failed("Choose an active employee you are allowed to prepare payroll for.");
        if (input.Shortage > 0 && !await MembersOf(LocalRoles.Cashier).AnyAsync(userId => userId == employee.Id, token))
            return PayrollResult.Failed("Cash shortage deductions can only be entered for employees assigned the Cashier role.");
        var money = new[]
        {
            input.CashAdvance, input.Shortage, input.ActualShortage,
            input.WeeklyWage, input.OtherWeeklyLossDeductions
        };
        if (money.Any(amount => amount != decimal.Round(amount, 2)))
            return PayrollResult.Failed("Amounts may contain up to two decimal places.");

        var calculation = PayrollCalculation.Calculate(input);
        if (calculation.NetPay < 0) return PayrollResult.Failed("Deductions exceed gross pay. Review the amounts before continuing.");
        PayrollEntry entry;
        if (id.HasValue)
        {
            var existing = await VisibleEntries(actor).SingleOrDefaultAsync(item => item.Id == id, token);
            if (admin || existing is null || existing.Revision != revision ||
                existing.Status is not (PayrollStatus.Pending or PayrollStatus.Returned) ||
                existing.EmployeeId != employee.Id || existing.Month != month || existing.Cutoff != input.Cutoff)
                return PayrollResult.Failed("Reload the request. Only your own pending or returned requests can be revised.");
            entry = existing;
        }
        else
        {
            entry = new() { Id = Guid.NewGuid(), EmployeeId = employee.Id, Month = month, Cutoff = input.Cutoff };
            db.Add(entry);
        }

        var now = DateTime.UtcNow;
        entry.EmployeeName = $"{employee.FirstName} {employee.LastName}".Trim();
        entry.PreparedBy = actorId;
        entry.PreparedAtUtc = now;
        entry.Status = admin ? PayrollStatus.Approved : PayrollStatus.Pending;
        entry.ReviewedBy = admin ? actorId : null;
        entry.ReviewedAtUtc = admin ? now : null;
        entry.ReviewNote = null;
        entry.Revision = Guid.NewGuid();
        entry.Snapshot = JsonSerializer.Serialize(new PayrollSnapshot(input, calculation, PayrollInput.RulesVersion));
        return await SaveAsync(entry, actorId, admin ? "Payroll.Created" : id.HasValue ? "Payroll.Revised" : "Payroll.Submitted", token);
    }

    public async Task<PayrollResult> ReviewAsync(ClaimsPrincipal actor, Guid id, Guid revision,
        bool approve, string? note, CancellationToken token)
    {
        var actorId = AdminId(actor);
        var entry = await db.Set<PayrollEntry>().SingleOrDefaultAsync(item => item.Id == id, token);
        if (entry is null || entry.Status != PayrollStatus.Pending || entry.Revision != revision)
            return PayrollResult.Failed("This request has changed. Reopen it before reviewing.");
        note = note?.Trim();
        if (note?.Length > 500 || (!approve && string.IsNullOrWhiteSpace(note)))
            return PayrollResult.Failed("Enter a reason of up to 500 characters when returning a request.");

        entry.Status = approve ? PayrollStatus.Approved : PayrollStatus.Returned;
        entry.ReviewedBy = actorId;
        entry.ReviewedAtUtc = DateTime.UtcNow;
        entry.ReviewNote = note;
        entry.Revision = Guid.NewGuid();
        return await SaveAsync(entry, actorId, approve ? "Payroll.Approved" : "Payroll.Returned", token);
    }

    public async Task<PayrollResult> RecordPaidAsync(ClaimsPrincipal actor, Guid id, Guid revision,
        CancellationToken token)
    {
        var actorId = AdminId(actor);
        try
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token) : null;
            var payrollEntries = db.Set<PayrollEntry>();
            var entry = await payrollEntries.SingleOrDefaultAsync(item => item.Id == id, token);
            if (entry is null || entry.Status != PayrollStatus.Approved || entry.Revision != revision)
                return PayrollResult.Failed("Only the current approved payroll can be marked paid.");

            string? reference = null;
            for (var attempt = 0; attempt < 32; attempt++)
            {
                var candidate = RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString(CultureInfo.InvariantCulture);
                if (await payrollEntries.AnyAsync(item => item.PaymentReference == candidate, token)) continue;
                reference = candidate;
                break;
            }
            if (reference is null)
                return PayrollResult.Failed("Could not assign a payment reference. Try marking payroll paid again.");

            entry.Status = PayrollStatus.Paid;
            entry.PaidBy = actorId;
            entry.PaidAtUtc = DateTime.UtcNow;
            entry.PaymentReference = reference;
            entry.Revision = Guid.NewGuid();
            var result = await SaveAsync(entry, actorId, "Payroll.Paid", token);
            if (result.Error is null && transaction is not null) await transaction.CommitAsync(token);
            return result;
        }
        catch (Exception exception) when (exception is SqlException { Number: 1205 or 1222 }
            or DbUpdateException { InnerException: SqlException { Number: 1205 or 1222 } })
        {
            return PayrollResult.Failed("Payroll changed while recording payment. Reload the record and try again.");
        }
    }

    private IQueryable<LocalApplicationUser> EligibleEmployees(ClaimsPrincipal actor)
    {
        var actorId = ActorId(actor);
        var technical = MembersOf(LocalRoles.SuperAdmin);
        var employees = db.Users.AsNoTracking().Where(user => user.IsActive && !technical.Contains(user.Id));
        if (actor.IsInRole(LocalRoles.Admin)) return employees;
        var admins = MembersOf(LocalRoles.Admin);
        return employees.Where(user => user.Id != actorId && !admins.Contains(user.Id));
    }

    private IQueryable<Guid> MembersOf(string roleName) =>
        from membership in db.UserRoles
        join role in db.Roles on membership.RoleId equals role.Id
        where role.Name == roleName
        select membership.UserId;

    private IQueryable<PayrollEntry> VisibleEntries(ClaimsPrincipal actor)
    {
        var id = ActorId(actor);
        var entries = db.Set<PayrollEntry>();
        if (actor.IsInRole(LocalRoles.Admin)) return entries;
        var admins = MembersOf(LocalRoles.Admin);
        return entries.Where(entry => entry.PreparedBy == id && entry.EmployeeId != id && !admins.Contains(entry.EmployeeId));
    }

    private static Guid ActorId(ClaimsPrincipal actor) =>
        !actor.IsInRole(LocalRoles.SuperAdmin) && (actor.IsInRole(LocalRoles.Admin) || actor.IsInRole(LocalRoles.Manager)) &&
        Guid.TryParse(actor.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : throw new UnauthorizedAccessException();

    private static Guid AdminId(ClaimsPrincipal actor) =>
        actor.IsInRole(LocalRoles.Admin) ? ActorId(actor) : throw new UnauthorizedAccessException();

    private static PayrollSnapshot ReadSnapshot(PayrollEntry entry) =>
        JsonSerializer.Deserialize<PayrollSnapshot>(entry.Snapshot) ?? throw new InvalidDataException("Payroll calculation missing.");

    private async Task<PayrollResult> SaveAsync(PayrollEntry entry, Guid actorId, string action, CancellationToken token)
    {
        db.EmployeeAuditLogs.Add(new EmployeeAuditLog
        {
            ActorUserId = actorId, TargetUserId = entry.EmployeeId, Action = action,
            NewValue = $"{entry.Month:yyyy-MM}, cutoff {entry.Cutoff}"
        });
        try
        {
            await db.SaveChangesAsync(token);
            return new(entry.Id, null);
        }
        catch (DbUpdateConcurrencyException)
        {
            return PayrollResult.Failed("The payroll changed. Reload the record and try again.");
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return PayrollResult.Failed("Payroll already exists for this employee and cutoff. Open the existing record.");
        }
    }
}
