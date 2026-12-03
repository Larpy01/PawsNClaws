using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace PawsNClaws.Local;

public static class WorkspaceAppearance
{
    private const string SessionKey = "paws.appearance.session";
    private const string SignInThemeCookie = "paws_sign_in_theme";
    public const string DefaultsClaim = "paws.workspace.defaults";

    public static string GetTheme(HttpContext context) =>
        ReadPreference(context, "theme") == "dark" ? "dark" : "light";

    public static string GetSignInTheme(HttpContext context) =>
        context.Request.Cookies[SignInThemeCookie] == "dark" ? "dark" : "light";

    public static string GetContrast(HttpContext context) =>
        ReadPreference(context, "contrast") == "high" ? "high" : "standard";

    public static bool GetSidebarExpanded(HttpContext context) => ReadPreference(context, "sidebar") == "true";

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
            DeletePreference(request, $"paws_sidebar_{scope}");
        }
        ResetSignInTheme(request);
        return Task.CompletedTask;
    }

    public static void ApplyDefaults(HttpContext context, string theme, string contrast, bool expanded)
    {
        if (GetSessionScope(context) is not { } scope) return;
        var options = new CookieOptions { Path = "/", SameSite = SameSiteMode.Lax, Secure = context.Request.IsHttps };
        context.Response.Cookies.Append($"paws_theme_{scope}", theme, options);
        context.Response.Cookies.Append($"paws_contrast_{scope}", contrast, options);
        context.Response.Cookies.Append($"paws_sidebar_{scope}", expanded ? "true" : "false", options);
    }

    private static string? ReadPreference(HttpContext context, string name)
    {
        if (GetSessionScope(context) is not { } scope) return null;
        var defaults = context.User.FindFirstValue(DefaultsClaim)?.Split('|');
        var index = name switch { "theme" => 0, "contrast" => 1, _ => 2 };
        return context.Request.Cookies[$"paws_{name}_{scope}"] ?? (defaults?.Length == 3 ? defaults[index] : null);
    }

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
