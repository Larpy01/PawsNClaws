namespace PawsNClaws.Domain.Entities;

public sealed class WebsiteSyncStatus
{
    public const int CurrentId = 1;
    public static readonly TimeSpan MaximumAge = TimeSpan.FromMinutes(3);

    public int Id { get; set; } = CurrentId;
    public DateTime CheckedAtUtc { get; set; }
    public bool Succeeded { get; set; }
}
