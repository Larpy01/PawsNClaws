using System.ComponentModel.DataAnnotations;
using PawsNClaws.Application;
using PawsNClaws.Domain.Entities;

namespace PawsNClaws.Web.Models;

public sealed class PickupOrderForm
{
    public Guid SubmissionId { get; set; }
    [Required, Display(Name = "Mobile number"), RegularExpression(InputFormats.PhonePattern, ErrorMessage = InputFormats.PhoneError)]
    public string Phone { get; set; } = "";
}

public sealed record CartLine(Guid ProductId, string Name, int Quantity, decimal UnitPrice, int Available);
public sealed record CartPage(IReadOnlyList<CartLine> Items, PickupOrderForm Input)
{
    public decimal Total => Items.Sum(item => item.Quantity * item.UnitPrice);
    public bool CanOrder => Items.Count > 0 && Items.All(item => item.Available >= item.Quantity);
    public WebsiteOrderLine[] OrderLines() =>
        Items.Select(item => new WebsiteOrderLine(item.ProductId, item.Name, item.Quantity, item.UnitPrice)).ToArray();
}

public sealed record PickupOrderReview(Guid SubmissionId, string Phone, decimal Total, WebsiteOrderLine[] Items);
public sealed record PickupOrderReviewPage(PickupOrderReview Order, string Confirmation);

public sealed record PickupOrderPage(WebsiteOrder Order, IReadOnlyList<WebsiteOrderLine> Items)
{
    public static string Status(WebsiteOrder order) => order.Status switch
    {
        WebsiteOrderStatus.Completed => "Paid and collected",
        WebsiteOrderStatus.Declined => "Declined",
        WebsiteOrderStatus.Refunded => "Refunded",
        _ => order.DeliveredToShopAtUtc.HasValue ? "Received by shop" : "Pending delivery to shop"
    };
}
