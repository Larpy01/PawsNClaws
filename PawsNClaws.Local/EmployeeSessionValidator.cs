using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using PawsNClaws.Infastructure.Identity.Local;

namespace PawsNClaws.Local;

internal sealed class EmployeeSessionValidator(
    IOptions<SecurityStampValidatorOptions> options,
    SignInManager<LocalApplicationUser> signInManager,
    ILoggerFactory logger)
    : SecurityStampValidator<LocalApplicationUser>(options, signInManager, logger)
{
    protected override async Task<LocalApplicationUser?> VerifySecurityStamp(ClaimsPrincipal? principal)
    {
        var user = await base.VerifySecurityStamp(principal);
        return user is { IsActive: true } ? user : null;
    }

    protected override async Task SecurityStampVerified(LocalApplicationUser user, CookieValidatePrincipalContext context)
    {
        var shouldRenew = context.ShouldRenew;
        await base.SecurityStampVerified(user, context);
        if (context.Principal?.IsInRole(LocalRoles.SuperAdmin) == true)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        // Keep the fresh principal for authorization and let the cookie handler manage sliding expiration.
        context.ShouldRenew = shouldRenew;
        context.HttpContext.Features.Set(user);
    }
}
