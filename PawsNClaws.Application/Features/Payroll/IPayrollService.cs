using System.Security.Claims;
using PawsNClaws.Domain.Entities;

namespace PawsNClaws.Application.Features.Payroll;

public sealed record PayrollEmployee(Guid Id, string Name);
public sealed record PayrollRow(Guid Id, string EmployeeName, DateOnly Month, int Cutoff, PayrollStatus Status);
public sealed record PayrollDetails(PayrollEntry Entry, PayrollSnapshot Snapshot);
public sealed record PayrollResult(Guid? Id, string? Error)
{
    public static PayrollResult Failed(string error) => new(null, error);
}

public interface IPayrollService
{
    Task<IReadOnlyList<PayrollEmployee>> EmployeesAsync(ClaimsPrincipal actor, CancellationToken token);
    Task<IReadOnlyList<PayrollRow>> ListAsync(ClaimsPrincipal actor, int page, CancellationToken token);
    Task<PayrollDetails?> FindAsync(ClaimsPrincipal actor, Guid id, CancellationToken token);
    Task<PayrollEmployeeInputs> EmployeeInputsAsync(ClaimsPrincipal actor, Guid employeeId, string? month, int cutoff, CancellationToken token);
    Task<PayrollResult> SubmitAsync(ClaimsPrincipal actor, Guid? id, Guid? revision, PayrollInput input, CancellationToken token);
    Task<PayrollResult> ReviewAsync(ClaimsPrincipal actor, Guid id, Guid revision, bool approve, string? note, CancellationToken token);
    Task<PayrollResult> RecordPaidAsync(ClaimsPrincipal actor, Guid id, Guid revision, CancellationToken token);
}

public sealed record PayrollEmployeeInputs(int DaysWorked, int DaysAbsent, decimal MonthlyBasicSalary, string? Error = null)
{
    public string? CompensationError { get; init; }
    public string? PayGrade { get; init; }
    public bool SssApplies { get; init; } = true;
    public bool PhilHealthApplies { get; init; } = true;
    public bool PagIbigApplies { get; init; } = true;
    public void ApplyTo(PayrollInput input)
    {
        if (input.UseEmployeeRecords)
        {
            input.DaysWorked = DaysWorked;
            input.DaysAbsent = DaysAbsent;
        }
        input.MonthlyBasicSalary = MonthlyBasicSalary;
        input.SssApplies = SssApplies;
        input.PhilHealthApplies = PhilHealthApplies;
        input.PagIbigApplies = PagIbigApplies;
    }
}
