namespace PawsNClaws.Local.Models;

public static class RetailSaleReference
{
    public static string Format(Guid id) => "#" + id.ToString("N")[..8].ToUpperInvariant();
}
