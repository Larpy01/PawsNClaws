namespace PawsNClaws.Domain.Entities;

public enum PayrollStatus { Pending, Approved, Returned, Paid }

public sealed class PayrollEntry
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; } = "";
    public DateOnly Month { get; set; }
    public int Cutoff { get; set; }
    public Guid PreparedBy { get; set; }
    public DateTime PreparedAtUtc { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewNote { get; set; }
    public Guid? PaidBy { get; set; }
    public DateTime? PaidAtUtc { get; set; }
    public string? PaymentReference { get; set; }
    public PayrollStatus Status { get; set; }
    public Guid Revision { get; set; }
    public string Snapshot { get; set; } = "";
}
