using System.ComponentModel.DataAnnotations;

namespace PawsNClaws.Local.Models.Authentication;

public sealed record AccountProfile(ProfileDetailsInput Details, ProfilePasswordInput Password, bool IsTechnical);

public sealed class ProfileDetailsInput
{
    [Required, StringLength(100), Display(Name = "First name")]
    public string FirstName { get; set; } = "";

    [Required, StringLength(100), Display(Name = "Last name")]
    public string LastName { get; set; } = "";

    [Required, EmailAddress, StringLength(256), Display(Name = "Sign-in email")]
    public string Email { get; set; } = "";

    [DataType(DataType.Password), Display(Name = "Current password")]
    public string? CurrentPassword { get; set; }
}

public sealed class ProfilePasswordInput
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";

    [Required, StringLength(256), DataType(DataType.Password), Display(Name = "New password")]
    public string NewPassword { get; set; } = "";

    [Required, Compare(nameof(NewPassword)), DataType(DataType.Password), Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = "";
}
