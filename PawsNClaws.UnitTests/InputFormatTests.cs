using PawsNClaws.Application;

namespace PawsNClaws.UnitTests;

public sealed class InputFormatTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("0912345678", false)]
    [InlineData("09123456789", true)]
    [InlineData("091234567890", false)]
    [InlineData("0912345678A", false)]
    [InlineData("０９１２３４５６７８９", false)]
    [InlineData("09123456789\n", false)]
    public void Mobile_number_requires_exactly_eleven_ascii_digits(string? value, bool expected) =>
        Assert.Equal(expected, InputFormats.IsPhone(value));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("AB123", null)]
    [InlineData("AB1234", "AB1234")]
    [InlineData("12345678901234567890123456789", "12345678901234567890123456789")]
    [InlineData("123456789012345678901234567890", "123456789012345678901234567890")]
    [InlineData("1234567890123456789012345678901", null)]
    [InlineData("  ab/12 34  ", "AB/1234")]
    [InlineData("A B 1 2 3", null)]
    [InlineData("------", null)]
    [InlineData("AB#123", null)]
    public void Payment_reference_checks_boundaries_then_normalizes(string? input, string? expected) =>
        Assert.Equal(expected, InputFormats.NormalizePaymentReference(input));
}
