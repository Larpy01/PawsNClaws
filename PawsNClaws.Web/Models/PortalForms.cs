using System.ComponentModel.DataAnnotations;
using PawsNClaws.Application;
using PawsNClaws.Domain.Entities;

namespace PawsNClaws.Web.Models;

public sealed class LoginForm
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(256)]
    public string Password { get; set; } = "";
}

public sealed class RegisterForm
{
    [Required, StringLength(100), Display(Name = "First name")]
    public string FirstName { get; set; } = "";

    [Required, StringLength(100), Display(Name = "Last name")]
    public string LastName { get; set; } = "";

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(256, MinimumLength = 8)]
    public string Password { get; set; } = "";

    [Range(typeof(bool), "true", "true", ErrorMessage = "An adult aged 18 or older must create the account.")]
    public bool IsAdult { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Accept the terms of service to create an account.")]
    public bool AcceptTerms { get; set; }

    public ShopProfileForm ShopProfile { get; set; } = new();
}

public sealed class ShopProfileForm
{
    [Display(Name = "Mobile number (optional)"), RegularExpression(InputFormats.PhonePattern, ErrorMessage = InputFormats.PhoneError)]
    public string? Phone { get; set; }

    public bool ShareWithShop { get; set; }
}

public sealed class PetForm
{
    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    [Required, RegularExpression("Cat|Dog", ErrorMessage = "Choose Cat or Dog.")]
    public string Species { get; set; } = "";

    [StringLength(100)]
    public string? Breed { get; set; }
}

public sealed class BookingForm
{
    [Required]
    public Guid? SubmissionId { get; set; }

    [Required, Display(Name = "Pet")]
    public Guid? PetId { get; set; }

    [Required, Display(Name = "Preferred date"), DataType(DataType.Date)]
    public DateOnly? PreferredDate { get; set; }

    [Required, Display(Name = "Mobile number"), RegularExpression(InputFormats.PhonePattern, ErrorMessage = InputFormats.PhoneError)]
    public string Phone { get; set; } = "";

    [StringLength(500)]
    public string? Notes { get; set; }
}

public sealed record BookingPage(BookingForm Input, IReadOnlyList<WebsitePet> Pets, DateOnly FirstDate, DateOnly LastDate);
public sealed record BookingSummary(string Pet, DateOnly PreferredDate, bool DeliveredToShop,
    DateTime? AppointmentStartsAtUtc, bool AppointmentCancelled, bool RequestCancelled, string? CancellationReason);
public sealed record PortalPage(string FirstName, IReadOnlyList<WebsitePet> Pets, IReadOnlyList<BookingSummary> Requests,
    IReadOnlyList<WebsiteOrder> Orders, DateTime? DataDeletionRequestedAtUtc, ShopProfileForm ShopProfile, bool BookingPushEnabled = false);
public sealed record ShopPage(string? Query, IReadOnlyList<WebsiteProduct> Products, int Page, bool HasMore);
