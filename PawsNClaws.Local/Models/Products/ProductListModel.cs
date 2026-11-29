using PawsNClaws.Application.Features.Products.DTOs;

namespace PawsNClaws.Local.Models.Products;

public sealed class ProductListModel
{
    public string? Query { get; init; }
    public string? Status { get; init; }
    public IReadOnlyList<ProductDto> Products { get; set; }
        = Array.Empty<ProductDto>();
}
