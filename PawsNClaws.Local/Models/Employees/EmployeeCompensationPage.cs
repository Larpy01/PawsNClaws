using System.ComponentModel.DataAnnotations;
using PawsNClaws.Domain.Entities;

namespace PawsNClaws.Local.Models.Employees;

public sealed record EmployeeCompensationRow(Guid Id, string Name, EmployeePayRate? Rate);
public sealed record EmployeeCompensationPage(DateOnly Month, int Page, int TotalPages, IReadOnlyList<EmployeeCompensationRow> Employees);

public sealed class EmployeeCompensationInput
{
    public Guid EmployeeId { get; set; }
    public Guid? Revision { get; set; }
    [Required]
    public string? Month { get; set; }
    [Required, StringLength(60)]
    public string PayGrade { get; set; } = string.Empty;
    [Range(typeof(decimal), "0.01", "999999999")]
    public decimal MonthlySalary { get; set; }
    public bool SssApplies { get; set; }
    public bool PhilHealthApplies { get; set; }
    public bool PagIbigApplies { get; set; }
}
