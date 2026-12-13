namespace PawsNClaws.Domain.Entities;

public class Customer
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? TermsAcceptedAtUtc { get; set; }

    public string? TermsVersion { get; set; }

    public DateTime? DataDeletionRequestedAtUtc { get; set; }

    public DateTime? BookingPushEnabledAtUtc { get; set; }

    public string? ShopPhone { get; set; }
    public Guid? ShopProfileRevision { get; set; }
    public Guid? PublishedShopProfileRevision { get; set; }
}
