namespace PawsNClaws.Domain.Entities;

public enum WebsiteBookingPushKind { Confirmed, Cancelled }
public enum WebsiteBookingPushOutcome { Accepted, NoSubscription, Suppressed, Expired, Failed }

public sealed class WebsiteBookingPush
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BookingId { get; set; }
    public Guid DecisionRevision { get; set; }
    public WebsiteBookingPushKind Kind { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime NextAttemptUtc { get; set; }
    public int Attempts { get; set; }
    public DateTime? FinishedAtUtc { get; set; }
    public WebsiteBookingPushOutcome? Outcome { get; set; }
}
