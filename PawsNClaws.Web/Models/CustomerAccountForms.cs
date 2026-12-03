using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace PawsNClaws.Web.Models;

public sealed class CustomerDetailsForm
{
    [Required, StringLength(100), Display(Name = "First name")]
    public string FirstName { get; set; } = "";

    [Required, StringLength(100), Display(Name = "Last name")]
    public string LastName { get; set; } = "";

    [Required, EmailAddress, StringLength(256), Display(Name = "Sign-in email")]
    public string Email { get; set; } = "";

    [DataType(DataType.Password), StringLength(256), Display(Name = "Current password")]
    public string? CurrentPassword { get; set; }
}

public sealed class CustomerPasswordForm
{
    [Required, DataType(DataType.Password), StringLength(256), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(256, MinimumLength = 8), Display(Name = "New password")]
    public string NewPassword { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(256), Compare(nameof(NewPassword)), Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = "";
}

public sealed record CustomerProfilePage(CustomerDetailsForm Details, CustomerPasswordForm Password);

public sealed class CustomerSettingsForm
{
    public const string ReduceMotionClaim = "paws.customer.reduce-motion";
    public const string DisplayClaim = "paws.customer.display";

    [EnumDataType(typeof(WebsiteTheme))]
    public WebsiteTheme Theme { get; set; }

    [Display(Name = "Text size"), EnumDataType(typeof(WebsiteTextSize))]
    public WebsiteTextSize TextSize { get; set; }

    [Display(Name = "Higher contrast")]
    public bool HighContrast { get; set; }

    [Display(Name = "Underline links")]
    public bool UnderlineLinks { get; set; }

    [Display(Name = "Reduce animations on this website")]
    public bool ReduceMotion { get; set; }

    public string ToClaimValue() => $"{Theme}:{TextSize}:{(HighContrast ? 1 : 0)}:{(UnderlineLinks ? 1 : 0)}:{(ReduceMotion ? 1 : 0)}";

    public static CustomerSettingsForm FromClaims(IEnumerable<Claim> claims)
    {
        var values = claims.FirstOrDefault(claim => claim.Type == DisplayClaim)?.Value.Split(':');
        if (values is { Length: 5 } &&
            Enum.TryParse<WebsiteTheme>(values[0], out var theme) && Enum.IsDefined(theme) &&
            Enum.TryParse<WebsiteTextSize>(values[1], out var size) && Enum.IsDefined(size))
            return new()
            {
                Theme = theme, TextSize = size, HighContrast = values[2] == "1",
                UnderlineLinks = values[3] == "1", ReduceMotion = values[4] == "1"
            };

        return new() { ReduceMotion = claims.Any(claim => claim.Type == ReduceMotionClaim && claim.Value == "true") };
    }
}

public enum WebsiteTheme { [Display(Name = "Use device setting")] System, Light, Dark }
public enum WebsiteTextSize { Standard, Large, [Display(Name = "Extra large")] ExtraLarge }
