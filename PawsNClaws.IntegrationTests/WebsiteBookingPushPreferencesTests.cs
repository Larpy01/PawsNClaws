using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Cloud;
using PawsNClaws.Infastructure.Persistence.Cloud;
using WebsiteAccountController = PawsNClaws.Web.Controllers.AccountController;

namespace PawsNClaws.IntegrationTests;

public sealed class WebsiteBookingPushPreferencesTests
{
    [Fact]
    public async Task Permission_changes_require_authentication_and_antiforgery_and_mint_only_the_signed_in_customers_identity()
    {
        var token = TestContext.Current.CancellationToken;
        var customer = new Customer { FirstName = "Synthetic", LastName = "Customer", Email = "push@example.test" };
        var other = new Customer { FirstName = "Other", LastName = "Customer", Email = "other@example.test" };
        var appId = Guid.NewGuid().ToString("D");
        var databaseName = Guid.NewGuid().ToString("N");
        const string password = "Synthetic-WEB!67";
        using var signingKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var privatePem = signingKey.ExportECPrivateKeyPem();
        await using var webpage = new WebApplicationFactory<WebsiteAccountController>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            [
                new("OneSignal:Enabled", "true"),
                new("OneSignal:AllowLocalhost", "true"),
                new("OneSignal:AppId", appId),
                new("OneSignal:IdentityVerificationKey", privatePem)
            ]));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<CloudDbContext>>();
                services.RemoveAll<DbContextOptions<CloudDbContext>>();
                services.RemoveAll<CloudDbContext>();
                services.AddDbContext<CloudDbContext>(options => options.UseInMemoryDatabase(databaseName));
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
            });
        });

        using var browser = webpage.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost:7000"),
            AllowAutoRedirect = false
        });
        await using (var seed = webpage.Services.CreateAsyncScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<CloudDbContext>();
            db.Customers.AddRange(customer, other);
            await db.SaveChangesAsync(token);
            var users = seed.ServiceProvider.GetRequiredService<UserManager<CloudApplicationUser>>();
            var created = await users.CreateAsync(new CloudApplicationUser
            {
                CustomerId = customer.Id,
                UserName = customer.Email,
                Email = customer.Email
            }, password);
            Assert.True(created.Succeeded);
        }

        const string enrollment = "/Account/booking-notifications/";
        using var anonymous = await browser.PostAsync(enrollment + "enable", new FormUrlEncodedContent([]), token);
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        Assert.Contains("/Account/Login", anonymous.Headers.Location?.AbsolutePath);

        var loginToken = await LocalAppFactory.GetAntiforgeryTokenAsync(browser, "/Account/Login");
        using var login = await browser.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = loginToken,
            ["Email"] = customer.Email,
            ["Password"] = password
        }), token);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        using var missingCsrf = await browser.PostAsync(enrollment + "enable", new FormUrlEncodedContent([]), token);
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);

        var settingsToken = await LocalAppFactory.GetAntiforgeryTokenAsync(browser, "/Account");
        async Task<HttpResponseMessage> WithConsentTokenAsync(string action)
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = settingsToken,
                ["customerId"] = other.Id.ToString(),
                ["externalId"] = other.Id.ToString("N"),
                ["background"] = "true"
            });
            return await browser.PostAsync(enrollment + action, form, token);
        }

        using var beforeConsent = await WithConsentTokenAsync("identity");
        Assert.Equal(HttpStatusCode.Redirect, beforeConsent.StatusCode);
        using var enable = await WithConsentTokenAsync("enable");
        enable.EnsureSuccessStatusCode();
        Assert.True(enable.Headers.CacheControl?.NoStore);
        var data = await enable.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
        Assert.Equal(customer.Id.ToString("N"), data.GetProperty("externalId").GetString());

        using var publicKey = ECDsa.Create(signingKey.ExportParameters(includePrivateParameters: false));
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(data.GetProperty("token").GetString(),
            new TokenValidationParameters
            {
                ValidIssuer = appId,
                ValidateAudience = false,
                RequireSignedTokens = true,
                IssuerSigningKey = new ECDsaSecurityKey(publicKey),
                ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256]
            });
        Assert.True(validation.IsValid, validation.Exception?.Message);
        var jwt = Assert.IsType<JsonWebToken>(validation.SecurityToken);
        Assert.Equal(customer.Id.ToString("N"),
            jwt.GetPayloadValue<JsonElement>("identity").GetProperty("external_id").GetString());

        using var refresh = await WithConsentTokenAsync("identity");
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        await VerifyStoredConsentAsync(expected: true);
        using var disable = await WithConsentTokenAsync("disable");
        Assert.Equal(HttpStatusCode.NoContent, disable.StatusCode);
        using var afterOptOut = await WithConsentTokenAsync("identity");
        Assert.Equal(HttpStatusCode.Redirect, afterOptOut.StatusCode);
        await VerifyStoredConsentAsync(expected: false);

        async Task VerifyStoredConsentAsync(bool expected)
        {
            await using var scope = webpage.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
            var state = await db.Customers.ToDictionaryAsync(item => item.Id, item => item.BookingPushEnabledAtUtc, token);
            Assert.Equal(expected, state[customer.Id].HasValue);
            Assert.Null(state[other.Id]);
        }
    }
}
