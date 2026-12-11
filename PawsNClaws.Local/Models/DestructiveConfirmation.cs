namespace PawsNClaws.Local.Models;

public static class DestructiveConfirmation
{
    public static string RecoveryLabel(DateTime finishedAt) =>
        finishedAt.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    public static bool Matches(string? supplied, string expected) =>
        string.Equals(supplied?.Trim(), expected, StringComparison.Ordinal);
}
