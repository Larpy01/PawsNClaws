using System.Globalization;

namespace PawsNClaws.Local.Models;

public static class PhilippineMoney
{
    public static string Format(decimal amount) =>
        (amount < 0 ? "-₱" : "₱") + Math.Abs(amount).ToString("N2", CultureInfo.InvariantCulture);
}
