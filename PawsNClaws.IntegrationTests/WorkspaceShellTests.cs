using Microsoft.Extensions.DependencyInjection;
using PawsNClaws.Application.Features.Reports;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Domain.Enums;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.IntegrationTests;

public sealed class WorkspaceShellTests(LocalAppFactory app) : IClassFixture<LocalAppFactory>
{
    [Fact]
    public async Task Dashboard_summaries_reuse_the_same_window_and_refresh_on_the_next_window()
    {
        var token = TestContext.Current.CancellationToken;
        // Philippine midnight separates the dashboard days and also starts a new cache window.
        var now = new DateTime(2026, 11, 28, 15, 59, 45, DateTimeKind.Utc);
        var metrics = app.Services.GetRequiredService<IDashboardMetrics>();
        var first = await metrics.OperationsAsync(now, token);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
            db.Add(new RetailSale
            {
                Id = Guid.NewGuid(), RecordedAtUtc = now, Total = 120m, Tendered = 120m,
                PaymentMethod = RetailPaymentMethod.Cash
            });
            await db.SaveChangesAsync(token);
        }

        var sameWindow = await metrics.OperationsAsync(now.AddSeconds(5), token);
        Assert.Same(first, sameWindow);
        var nextWindow = await metrics.OperationsAsync(now.AddSeconds(15), token);
        Assert.Equal(first.CashSales + 120m, nextWindow.CashSales);
        Assert.Equal(new DateOnly(2026, 11, 29), nextWindow.Days[^1].Date);
        var technical = await metrics.TechnicalAsync(now.AddSeconds(15), token);
        Assert.Same(technical, await metrics.TechnicalAsync(now.AddSeconds(20), token));
    }

    [Fact]
    public async Task Dashboard_renders_metrics_and_scopes_saved_appearance_to_the_shell()
    {
        var token = TestContext.Current.CancellationToken;
        var manager = await app.CreateEmployeeAsync(LocalRoles.Manager);
        using var client = app.CreateBrowser();
        using var login = await LocalAppFactory.SignInAsync(client, manager);
        var initial = await client.GetStringAsync("/Dashboard", token);
        var scope = System.Text.RegularExpressions.Regex.Match(initial, "data-appearance-scope=\"([a-f0-9]{32})\"").Groups[1].Value;
        Assert.NotEmpty(scope);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Dashboard");
        request.Headers.Add("Cookie", $"paws_sidebar_{scope}=true; paws_theme_{scope}=dark");
        using var response = await client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = await response.Content.ReadAsStringAsync(token);

        Assert.Contains("data-sidebar-expanded=\"true\"", html);
        Assert.Contains("data-theme=\"dark\"", html);
        Assert.Contains("data-bs-theme=\"dark\"", html);
        Assert.Contains("id=\"shell-command\"", html);
        Assert.Contains("id=\"shell-help\"", html);
        Assert.Contains("popovertarget=\"shell-support-menu\"", html);
        Assert.Contains("data-open-dialog=\"shell-accessibility\"", html);
        Assert.Contains("data-appearance=\"contrast\"", html);
        Assert.DoesNotContain("shell-search shell-help", html);
        Assert.Contains("data-sidebar-toggle", html);
        Assert.Contains("Appointments today", html);
        Assert.Contains("Grooming activity", html);
        Assert.Contains("Retail sales by payment", html);
        Assert.DoesNotContain("href=\"/Customers/New\"", html);
        Assert.DoesNotContain("href=\"/GroomingCatalog/New\"", html);
        Assert.DoesNotContain("href=\"/Employees\"", html);

        var cashier = await app.CreateEmployeeAsync(LocalRoles.Cashier);
        using var cashierClient = app.CreateBrowser();
        using var cashierLogin = await LocalAppFactory.SignInAsync(cashierClient, cashier);
        var cashierDashboard = await cashierClient.GetStringAsync("/Dashboard", token);
        Assert.DoesNotContain("Grooming activity", cashierDashboard);
    }

    [Fact]
    public async Task Saved_defaults_follow_the_employee_to_a_new_browser()
    {
        var token = TestContext.Current.CancellationToken;
        var manager = await app.CreateEmployeeAsync(LocalRoles.Manager);
        using var client = app.CreateBrowser();
        using var login = await LocalAppFactory.SignInAsync(client, manager);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["theme"] = "dark", ["contrast"] = "high", ["sidebarExpanded"] = "true",
            ["__RequestVerificationToken"] = await LocalAppFactory.GetAntiforgeryTokenAsync(client, "/Settings")
        });
        using var saved = await client.PostAsync("/Settings/defaults", form, token);
        Assert.Equal(System.Net.HttpStatusCode.Redirect, saved.StatusCode);

        using var newBrowser = app.CreateBrowser();
        using var newLogin = await LocalAppFactory.SignInAsync(newBrowser, manager);
        var home = await newBrowser.GetStringAsync("/Dashboard", token);
        Assert.Contains("data-theme=\"dark\"", home);
        Assert.Contains("data-contrast=\"high\"", home);
        Assert.Contains("data-sidebar-expanded=\"true\"", home);
        var other = await app.CreateEmployeeAsync(LocalRoles.Manager);
        using var otherBrowser = app.CreateBrowser();
        using var otherLogin = await LocalAppFactory.SignInAsync(otherBrowser, other);
        Assert.Contains("data-theme=\"light\"", await otherBrowser.GetStringAsync("/Dashboard", token));
    }

    [Theory]
    [InlineData("/Account/Login", "Employee sign-in")]
    [InlineData("/system-admin/login", "SuperAdmin sign-in")]
    public async Task Sign_in_pages_use_separate_forms_outside_the_dashboard_shell(string path, string heading)
    {
        var token = TestContext.Current.CancellationToken;
        using var client = app.CreateBrowser();
        var html = await client.GetStringAsync(path, token);
        Assert.Contains(heading, html);
        Assert.Contains($"action=\"{path}\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("__RequestVerificationToken", html);
        Assert.DoesNotContain("id=\"workspace-sidebar\"", html);
        Assert.DoesNotContain("/css/shell.css", html);
    }
}
