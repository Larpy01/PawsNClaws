using System.ComponentModel.DataAnnotations;

namespace PawsNClaws.Local.Models.Authentication;

public sealed class LoginViewModel
{
    [Required]
    [EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password), StringLength(256)]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }
}
