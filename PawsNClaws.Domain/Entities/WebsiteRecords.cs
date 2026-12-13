namespace PawsNClaws.Domain.Entities;

public sealed class WebsitePet
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public string Name { get; set; } = "";
    public string Species { get; set; } = "";
    public string? Breed { get; set; }
}

public sealed class WebsiteGroomingRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public Guid PetId { get; set; }
    public string Phone { get; set; } = "";
    public DateOnly PreferredDate { get; set; }
    public string? Notes { get; set; }
    public DateTime SubmittedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DeliveredToShopAtUtc { get; set; }
    public DateTime? AppointmentStartsAtUtc { get; set; }
    public bool AppointmentCancelled { get; set; }
    public bool RequestCancelled { get; set; }
    public string? CancellationReason { get; set; }
    public Guid? BookingPushRevision { get; set; }
}

public sealed class WebsiteProduct
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public int AvailableQuantity { get; set; }
    public string? Category { get; set; }
    public string? Description { get; set; }
}

public sealed class WebsiteBookingInboxItem
{
    public Guid Id { get; set; }
    public string CustomerName { get; set; } = "";
    public string PetName { get; set; } = "";
    public string PetSpecies { get; set; } = "";
    public string? PetBreed { get; set; }
    public string Phone { get; set; } = "";
    public DateOnly PreferredDate { get; set; }
    public string? Notes { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public Guid? AppointmentId { get; set; }
    public DateTime? AppointmentStartsAtUtc { get; set; }
    public bool AppointmentCancelled { get; set; }
    public bool RequestCancelled { get; set; }
    public string? CancellationReason { get; set; }
    public Guid? DecisionRevision { get; set; }
    public Guid? PublishedRevision { get; set; }
}

public enum WebsiteOrderStatus { Pending, Completed, Declined, Refunded }

public sealed record WebsiteOrderLine(Guid ProductId, string Name, int Quantity, decimal UnitPrice);

public sealed class WebsiteOrder
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public string Phone { get; set; } = "";
    public string ItemsJson { get; set; } = "";
    public decimal Total { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public DateTime? DeliveredToShopAtUtc { get; set; }
    public WebsiteOrderStatus Status { get; set; }
    public string? DecisionNote { get; set; }
}

public sealed class WebsiteOrderInboxItem
{
    public Guid Id { get; set; }
    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string ItemsJson { get; set; } = "";
    public decimal Total { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public WebsiteOrderStatus Status { get; set; }
    public string? DecisionNote { get; set; }
    public Guid? DecisionRevision { get; set; }
    public Guid? PublishedRevision { get; set; }
}
