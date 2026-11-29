using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace PawsNClaws.Local;

public static class WorkspaceAppearance
{
    private const string SessionKey = "paws.appearance.session";
    private const string SignInThemeCookie = "paws_sign_in_theme";

    public static string GetTheme(HttpContext context) =>
        ReadPreference(context, "theme") == "dark" ? "dark" : "light";

    public static string GetSignInTheme(HttpContext context) =>
        context.Request.Cookies[SignInThemeCookie] == "dark" ? "dark" : "light";

    public static string GetContrast(HttpContext context) =>
        ReadPreference(context, "contrast") == "high" ? "high" : "standard";

    public static string? GetSessionScope(HttpContext context) =>
        context.User.Identity?.IsAuthenticated == true &&
        Guid.TryParseExact(context.User.FindFirstValue(SessionKey), "N", out var scope)
            ? scope.ToString("N")
            : null;

    public static Task StartSessionAsync(CookieSigningInContext context)
    {
        context.Properties.Items[SessionKey] = Guid.NewGuid().ToString("N");
        ResetSignInTheme(context.HttpContext);
        return Task.CompletedTask;
    }

    public static void ApplySession(CookieValidatePrincipalContext context)
    {
        if (context.Principal?.Identity is ClaimsIdentity { IsAuthenticated: true } identity &&
            context.Properties.Items.TryGetValue(SessionKey, out var scope) &&
            scope is not null && !identity.HasClaim(claim => claim.Type == SessionKey))
        {
            identity.AddClaim(new Claim(SessionKey, scope));
        }
    }

    public static Task EndSessionAsync(CookieSigningOutContext context)
    {
        var request = context.HttpContext;
        if (GetSessionScope(request) is { } scope)
        {
            DeletePreference(request, $"paws_theme_{scope}");
            DeletePreference(request, $"paws_contrast_{scope}");
        }
        ResetSignInTheme(request);
        return Task.CompletedTask;
    }

    private static string? ReadPreference(HttpContext context, string name) =>
        GetSessionScope(context) is { } scope ? context.Request.Cookies[$"paws_{name}_{scope}"] : null;

    private static void ResetSignInTheme(HttpContext context)
    {
        DeletePreference(context, SignInThemeCookie);
        DeletePreference(context, "paws_theme");
        DeletePreference(context, "paws_contrast");
    }

    private static void DeletePreference(HttpContext context, string name) =>
        context.Response.Cookies.Delete(name, new CookieOptions
        {
            Path = "/", SameSite = SameSiteMode.Lax, Secure = context.Request.IsHttps
        });
}
