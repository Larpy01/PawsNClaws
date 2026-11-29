using PawsNClaws.Domain.Entities;

namespace PawsNClaws.Local.Models;

public sealed record WebsitePickupPage(WebsiteOrderInboxItem Order, IReadOnlyList<WebsiteOrderLine> Items);
