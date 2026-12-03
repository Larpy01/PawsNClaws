using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PawsNClaws.Infastructure.Identity.Cloud;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Web.Models;

namespace PawsNClaws.Web.Services;

public sealed class CustomerProfileService(
    CloudDbContext db, UserManager<CloudApplicationUser> users, SignInManager<CloudApplicationUser> signIn)
{
    public Task<CustomerDetailsForm?> ReadAsync(Guid id, CancellationToken token) =>
        db.Customers.AsNoTracking().Where(customer => customer.Id == id)
            .Select(customer => new CustomerDetailsForm
            {
                FirstName = customer.FirstName, LastName = customer.LastName, Email = customer.Email
            }).SingleOrDefaultAsync(token);

    public async Task<(IdentityResult Result, bool EmailChanged)> SaveAsync(
        CloudApplicationUser user, Guid id, CustomerDetailsForm input, CancellationToken token)
    {
        var customer = await db.Customers.SingleOrDefaultAsync(record => record.Id == id, token);
        if (customer is null) return (Failure("CustomerMissing", "Your customer profile could not be found."), false);

        var email = input.Email.Trim().ToLowerInvariant();
        var changed = !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase);
        if (changed && !await VerifyAsync(user, input.CurrentPassword))
            return (Failure("PasswordMismatch", "Unable to verify your current password. Check it or try again later."), false);

        customer.FirstName = input.FirstName.Trim();
        customer.LastName = input.LastName.Trim();
        if (changed)
        {
            customer.Email = email;
            user.Email = email;
            user.UserName = email;
            user.EmailConfirmed = false;
            user.SecurityStamp = Guid.NewGuid().ToString("N");
        }
        try
        {
            // The Identity store saves both tracked records in the same database operation.
            var result = await users.UpdateAsync(user);
            return (result, result.Succeeded && changed);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (Failure("ConcurrencyFailure", "Your profile changed. Reload the page and try again."), false);
        }
        catch (DbUpdateException exception) when (changed &&
            exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return (Failure("DuplicateEmail", "That email address is already in use."), false);
        }
    }

    public async Task<IdentityResult> ChangePasswordAsync(CloudApplicationUser user, CustomerPasswordForm input)
    {
        if (!await VerifyAsync(user, input.CurrentPassword))
            return Failure("PasswordMismatch", "Unable to verify your current password. Check it or try again later.");
        if (input.CurrentPassword == input.NewPassword)
            return Failure("PasswordUnchanged", "Choose a password different from your current password.");
        return await users.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
    }

    private async Task<bool> VerifyAsync(CloudApplicationUser user, string? password) =>
        !string.IsNullOrEmpty(password) && (await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)).Succeeded;

    private static IdentityResult Failure(string code, string description) =>
        IdentityResult.Failed(new IdentityError { Code = code, Description = description });
}
