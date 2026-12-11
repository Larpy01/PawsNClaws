namespace PawsNClaws.Domain.Entities;

public enum AttendanceStatus { Worked = 1, Absent, DayOff }

public sealed class EmployeeAttendance
{
    public Guid EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public AttendanceStatus Status { get; set; }
    public Guid RecordedBy { get; set; }
    public DateTime RecordedAtUtc { get; set; }
    public Guid Revision { get; set; }
}

public sealed class EmployeePayRate
{
    public Guid EmployeeId { get; set; }
    public DateOnly EffectiveMonth { get; set; }
    public decimal MonthlySalary { get; set; }
    public string? PayGrade { get; set; }
    public bool SssApplies { get; set; } = true;
    public bool PhilHealthApplies { get; set; } = true;
    public bool PagIbigApplies { get; set; } = true;
    public Guid RecordedBy { get; set; }
    public DateTime RecordedAtUtc { get; set; }
    public Guid Revision { get; set; }
}
