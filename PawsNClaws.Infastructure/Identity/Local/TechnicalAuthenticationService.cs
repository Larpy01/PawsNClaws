using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Infastructure.Identity.Local;

public sealed class TechnicalAuthenticationService(
    UserManager<LocalApplicationUser> users,
    SignInManager<LocalApplicationUser> signIn,
    LocalDbContext db)
{
    public async Task<ClaimsPrincipal?> SignInAsync(string email, string password)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (!await CanSignInAsync(user))
            return null;

        var result = await signIn.CheckPasswordSignInAsync(user!, password, lockoutOnFailure: true);
        // Previously enrolled accounts may still have Identity's two-factor flag set.
        var authenticated = result.Succeeded && (await users.ResetAccessFailedCountAsync(user!)).Succeeded;
        db.EmployeeAuditLogs.Add(new EmployeeAuditLog
        {
            ActorUserId = user!.Id, TargetUserId = user.Id,
            Action = authenticated ? "Security.TechnicalSignIn" :
                result.IsLockedOut ? "Security.TechnicalLockout" : "Security.TechnicalSignInFailed"
        });
        await db.SaveChangesAsync();
        return authenticated ? await signIn.CreateUserPrincipalAsync(user!) : null;
    }

    public async Task<ClaimsPrincipal?> RevalidateAsync(ClaimsPrincipal? principal)
    {
        if (principal is null)
            return null;

        var user = await signIn.ValidateSecurityStampAsync(principal);
        return await CanSignInAsync(user) ? await signIn.CreateUserPrincipalAsync(user!) : null;
    }

    private async Task<bool> CanSignInAsync(LocalApplicationUser? user) =>
        user is { IsActive: true } && await users.IsInRoleAsync(user, LocalRoles.SuperAdmin);
}
