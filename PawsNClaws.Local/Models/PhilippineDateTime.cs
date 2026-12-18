using System.Globalization;

namespace PawsNClaws.Local.Models;

public static class PhilippineDateTime
{
    private static readonly TimeZoneInfo TimeZone = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Singapore Standard Time" : "Asia/Manila");

    public static DateOnly Today => DateOnly.FromDateTime(ToLocal(DateTime.UtcNow));

    public static DateTime ToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZone);

    public static bool ValidFilterRange(DateOnly? from, DateOnly? through) =>
        from is not { Year: 1 } && through is not { Year: 1 or 9999 } &&
        (!from.HasValue || !through.HasValue || from.Value <= through.Value);

    public static DateTime? StartUtc(DateOnly? date) =>
        date.HasValue ? ToUtc(date.Value.ToDateTime(TimeOnly.MinValue)) : null;

    // SQL Server timestamps stored as UTC can come back with an unspecified kind.
    public static DateTime ToLocal(DateTime timestamp) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(timestamp, DateTimeKind.Utc), TimeZone);

    public static string FormatUtc(DateTime timestamp) =>
        ToLocal(timestamp).ToString("MM'/'dd'/'yyyy hh':'mm tt", CultureInfo.InvariantCulture);

    // Older orders did not capture submission time. Delivery is a different event.
    public static string FormatSubmission(DateTime submittedAtUtc) =>
        submittedAtUtc == default ? "Not recorded" : FormatUtc(submittedAtUtc);

    public static string FormatDate(DateOnly date) =>
        date.ToString("MM'/'dd'/'yyyy", CultureInfo.InvariantCulture);

    public static string FormatTimeUtc(DateTime timestamp) =>
        ToLocal(timestamp).ToString("hh':'mm tt", CultureInfo.InvariantCulture);
}
