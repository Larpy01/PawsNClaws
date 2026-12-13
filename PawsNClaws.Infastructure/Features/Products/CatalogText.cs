namespace PawsNClaws.Infastructure.Features.Products;

internal static class CatalogText
{
    internal static string NormalizeName(string? value) =>
        string.Join(" ", (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
