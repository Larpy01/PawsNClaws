using System.Text.RegularExpressions;

namespace PawsNClaws.Application;

public static class InputFormats
{
    public const int PhoneMaxLength = 11;
    public const string PhonePattern = @"[0-9]{11}";
    public const string PhoneError = "Enter exactly 11 digits without spaces or symbols, for example 09171234567.";

    public const int PaymentReferenceMaxLength = 30;
    public const string PaymentReferencePattern = @"(?=.*[A-Za-z0-9])(?:(?:[A-Za-z0-9_.]|/|-) *){5,29}(?:[A-Za-z0-9_.]|/|-)";
    public const string PaymentReferenceError = "Enter a receipt reference with at least 6 characters excluding spaces and at most 30 characters total. Use letters, digits, or common separators.";

    public static bool IsPhone(string? value) => Matches(value, PhoneMaxLength, PhonePattern);

    public static bool IsPaymentReference(string? value) => Matches(value, PaymentReferenceMaxLength, PaymentReferencePattern);

    public static string? NormalizePaymentReference(string? value)
    {
        value = value?.Trim(' ');
        if (!IsPaymentReference(value)) return null;
        return value!.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
    }

    private static bool Matches(string? value, int maxLength, string pattern) =>
        value is { Length: > 0 } && value.Length <= maxLength &&
        Regex.IsMatch(value, $@"\A(?:{pattern})\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
}
