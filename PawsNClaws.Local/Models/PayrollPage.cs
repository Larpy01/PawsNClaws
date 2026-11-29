using PawsNClaws.Application.Features.Payroll;

namespace PawsNClaws.Local.Models;

public sealed record PayrollPage(PayrollInput Input, IReadOnlyList<PayrollEmployee> Employees, bool IsAdmin,
    Guid? Id, Guid? Revision, PayrollCalculation? Preview);
