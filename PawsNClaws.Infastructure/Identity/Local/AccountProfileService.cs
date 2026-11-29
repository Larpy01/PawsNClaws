using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Infastructure.Identity.Local;

public sealed class AccountProfileService(
    UserManager<LocalApplicationUser> users,
    SignInManager<LocalApplicationUser> signIn,
    LocalDbContext db)
{
    public async Task<(IdentityResult Result, bool EmailChanged)> SaveDetailsAsync(
        LocalApplicationUser user, string firstName, string lastName, string email, string? currentPassword)
    {
        firstName = firstName.Trim();
        lastName = lastName.Trim();
        email = email.Trim();
        if (firstName.Length == 0 || lastName.Length == 0)
            return (Failure("NameRequired", "Enter your first and last name."), false);

        var emailChanged = !string.Equals(user.Email, email, StringComparison.Ordinal);
        if (emailChanged)
        {
            var verification = await VerifyPasswordAsync(user, currentPassword);
            if (!verification.Succeeded) return (verification, false);
        }

        if (!emailChanged && user.FirstName == firstName && user.LastName == lastName)
            return (IdentityResult.Success, false);

        user.FirstName = firstName;
        user.LastName = lastName;
        if (emailChanged)
        {
            user.Email = email;
            user.UserName = email;
            user.EmailConfirmed = false;
            // Persist the sign-in identifiers and session invalidation in the same Identity update.
            user.SecurityStamp = Guid.NewGuid().ToString("N");
        }

        IdentityResult result;
        try
        {
            result = await users.UpdateAsync(user);
        }
        catch (DbUpdateException exception) when (emailChanged &&
            exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            result = Failure("DuplicateEmail", "That email address is already in use.");
        }

        if (!result.Succeeded)
            await db.Entry(user).ReloadAsync();
        return (result, result.Succeeded && emailChanged);
    }

    public async Task<IdentityResult> ChangePasswordAsync(LocalApplicationUser user, string currentPassword, string newPassword)
    {
        var verification = await VerifyPasswordAsync(user, currentPassword);
        if (!verification.Succeeded) return verification;
        if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal))
            return Failure("PasswordUnchanged", "Choose a password different from your current password.");

        return await users.ChangePasswordAsync(user, currentPassword, newPassword);
    }

    private async Task<IdentityResult> VerifyPasswordAsync(LocalApplicationUser user, string? password)
    {
        if (string.IsNullOrEmpty(password))
            return Failure("PasswordMismatch", "Enter your current password.");

        var result = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (result.Succeeded) return IdentityResult.Success;
        return result.IsLockedOut
            ? Failure("LockedOut", "Account temporarily locked. Try again later.")
            : Failure("PasswordMismatch", "Unable to verify your current password.");
    }

    private static IdentityResult Failure(string code, string description) =>
        IdentityResult.Failed(new IdentityError { Code = code, Description = description });
}
