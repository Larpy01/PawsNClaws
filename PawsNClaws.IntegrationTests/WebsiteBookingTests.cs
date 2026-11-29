using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.SyncWorker;
using PawsNClaws.Web.Controllers;

namespace PawsNClaws.IntegrationTests;

public sealed class WebsiteBookingTests
{
    [Fact]
    public async Task Customer_can_submit_a_request_once_and_cannot_use_another_customers_pet()
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        using var first = website.CreateBrowser();
        using var second = website.CreateBrowser();
        using var anonymous = website.CreateBrowser();
        var guestPage = await anonymous.GetStringAsync("/Book", token);
        Assert.Contains("Sign in to request a visit", guestPage);
        Assert.Contains("Your booking stays a request", guestPage);
        using var restricted = await PostAsync(anonymous, "/Book", new(), "/Account/Login");
        Assert.Equal(HttpStatusCode.Redirect, restricted.StatusCode);
        Assert.StartsWith("/Account/Login", restricted.Headers.Location!.PathAndQuery);

        await RegisterAndSignInAsync(first, "elena@example.test");
        await RegisterAndSignInAsync(second, "nico@example.test");
        using var added = await PostAsync(first, "/Account/Pet", new() { ["Name"] = "QA_MARK Mochi", ["Species"] = "Dog" });
        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        await using var scope = website.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var pet = await db.WebsitePets.AsNoTracking().SingleAsync(token);

        var request = new Dictionary<string, string>
        {
            ["Input.PetId"] = pet.Id.ToString(),
            ["Input.SubmissionId"] = Guid.NewGuid().ToString(),
            ["Input.PreferredDate"] = DateTime.UtcNow.AddHours(8).AddDays(3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["Input.Phone"] = "09000000000"
        };
        using var rejected = await PostAsync(second, "/Book", new(request), "/Account/Pet");
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.False(await db.WebsiteGroomingRequests.AnyAsync(token));

        using var accepted = await PostAsync(first, "/Book", new(request));
        using var repeated = await PostAsync(first, "/Book", new(request));
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, repeated.StatusCode);
        Assert.Equal(pet.Id, await db.WebsiteGroomingRequests.Select(item => item.PetId).SingleAsync(token));
        var accountPage = await first.GetStringAsync("/Account", token);
        Assert.Contains("Pending delivery to shop", accountPage);
        Assert.DoesNotContain("QA_MARK Mochi", await second.GetStringAsync("/Account", token));

        await using var local = new LocalAppFactory();
        var manager = await local.CreateEmployeeAsync(LocalRoles.Manager);
        var groomer = await local.CreateEmployeeAsync(LocalRoles.Groomer);
        using var staff = local.CreateBrowser();
        using var staffLogin = await LocalAppFactory.SignInAsync(staff, manager);
        await using var services = SyncServices(local, website);
        using var sync = new Worker(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<Worker>.Instance);
        await sync.SyncOnceAsync(token);
        await sync.SyncOnceAsync(token);
        Assert.Contains("Received by shop", await first.GetStringAsync("/Account", token));

        await using var shopScope = local.Services.CreateAsyncScope();
        var shop = shopScope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var inbox = await shop.WebsiteBookingInbox.AsNoTracking().SingleAsync(token);
        var owner = new CustomerRecord { FirstName = "QA_MARK", LastName = "Customer", Phone = inbox.Phone };
        var localPet = new PetRecord { CustomerId = owner.Id, Name = pet.Name, Species = pet.Species };
        var estimate = new GroomingQuote { Id = Guid.NewGuid(), PetId = localPet.Id, LatestRevision = 1 };
        var appointment = new GroomingAppointment
        {
            PetId = localPet.Id, GroomerId = groomer.Id, EstimateId = estimate.Id, EstimateVersion = 1,
            StartsAtUtc = DateTime.UtcNow.AddDays(3), EndsAtUtc = DateTime.UtcNow.AddDays(3).AddMinutes(30),
            ScheduledAtUtc = DateTime.UtcNow, ScheduledBy = manager.Id
        };
        shop.AddRange(owner, localPet, estimate, appointment);
        await shop.SaveChangesAsync(token);
        var path = $"/OnlineBookings/Confirm/{inbox.Id}";
        owner.Phone = "09000000001";
        await shop.SaveChangesAsync(token);
        using var wrongPhone = await PostAsync(staff, path, new() { ["appointmentId"] = appointment.Id.ToString() }, "/CashDrawer");
        Assert.Equal(HttpStatusCode.OK, wrongPhone.StatusCode);
        Assert.Null(await shop.WebsiteBookingInbox.Select(item => item.AppointmentId).SingleAsync(token));
        owner.Phone = inbox.Phone;
        await shop.SaveChangesAsync(token);
        using var linked = await PostAsync(staff, path, new() { ["appointmentId"] = appointment.Id.ToString() });
        Assert.Equal(HttpStatusCode.Redirect, linked.StatusCode);
        await sync.SyncOnceAsync(token);
        Assert.Contains("Appointment confirmed", await first.GetStringAsync("/Account", token));

        using var cancelled = await PostAsync(staff, $"/GroomingAppointments/{appointment.Id}/Cancel", new()
        {
            ["revision"] = appointment.Revision.ToString(), ["reason"] = "QA test cancellation"
        }, "/GroomingAppointments?date=" + appointment.StartsAtUtc.AddHours(8).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Assert.Equal(HttpStatusCode.Redirect, cancelled.StatusCode);
        await sync.SyncOnceAsync(token);
        Assert.Contains("Appointment cancelled", await first.GetStringAsync("/Account", token));
    }

    [Fact]
    public async Task Manager_processes_a_website_only_pet_from_the_request_and_schedules_it_once()
    {
        var token = TestContext.Current.CancellationToken;
        await using var local = new LocalAppFactory();
        var manager = await local.CreateEmployeeAsync(LocalRoles.Manager);
        var cashier = await local.CreateEmployeeAsync(LocalRoles.Cashier);
        var groomer = await local.CreateEmployeeAsync(LocalRoles.Groomer);
        using var staff = local.CreateBrowser();
        using var readOnlyStaff = local.CreateBrowser();
        using var login = await LocalAppFactory.SignInAsync(staff, manager);
        using var cashierLogin = await LocalAppFactory.SignInAsync(readOnlyStaff, cashier);
        await using var scope = local.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8).AddDays(3));
        var inbox = new WebsiteBookingInboxItem
        {
            Id = Guid.NewGuid(), CustomerName = "QA_MARK Elena Mendoza", PetName = "Mochi", PetSpecies = "Dog",
            Phone = "09000000000", PreferredDate = date, SubmittedAtUtc = DateTime.UtcNow
        };
        var service = new GroomingService { Name = "QA_MARK Bath", DurationMinutes = 30, IsActive = true };
        db.AddRange(inbox, service, new GroomingPriceRule { ServiceId = service.Id, IsActive = true, Amount = 600 });
        await db.SaveChangesAsync(token);
        var process = $"/OnlineBookings/Confirm/{inbox.Id}";
        using var denied = await readOnlyStaff.GetAsync(process, token);
        Assert.Contains("/Account/AccessDenied", denied.Headers.Location?.OriginalString);
        var profile = $"/OnlineBookings/PrepareProfile/{inbox.Id}";
        var names = new Dictionary<string, string> { ["firstName"] = "QA_MARK Elena", ["lastName"] = "Mendoza" };
        using var missingConsent = await PostAsync(staff, profile, new(names), process);
        Assert.False(await db.Set<CustomerRecord>().AnyAsync(token));
        names["consent"] = "true";
        using var saved = await PostAsync(staff, profile, new(names), process);
        Assert.Equal(process, saved.Headers.Location?.OriginalString);
        using var profileReplay = await PostAsync(staff, profile, new(names), "/CashDrawer");
        Assert.Equal(process, profileReplay.Headers.Location?.OriginalString);
        Assert.Equal(inbox.Phone, await db.Set<CustomerRecord>().Select(item => item.Phone).SingleAsync(token));
        var pet = await db.Set<PetRecord>().AsNoTracking().SingleAsync(token);
        Assert.Equal(inbox.PetName, pet.Name);

        var estimateId = Guid.NewGuid();
        const string estimate = "/GroomingPlanning/Quote";
        using var estimated = await PostAsync(staff, estimate, new()
        {
            ["PetId"] = pet.Id.ToString(), ["TargetId"] = service.Id.ToString(),
            ["RequestId"] = estimateId.ToString(), ["websiteRequestId"] = inbox.Id.ToString()
        }, $"{estimate}?petId={pet.Id}&websiteRequestId={inbox.Id}");
        Assert.Equal(process, estimated.Headers.Location?.OriginalString);
        var options = await staff.GetStringAsync(process, token);
        Assert.Contains($"websiteRequestId={inbox.Id}", options);
        var schedule = $"/GroomingAppointments/New/{estimateId}";
        var form = $"{schedule}?version=1&websiteRequestId={inbox.Id}";
        var fields = new Dictionary<string, string>
        {
            ["version"] = "1", ["websiteRequestId"] = inbox.Id.ToString(), ["groomerId"] = groomer.Id.ToString(),
            ["startsAt"] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T10:00", ["durationMinutes"] = "30"
        };
        using var scheduled = await PostAsync(staff, schedule, new(fields), form);
        Assert.Equal("/OnlineBookings", scheduled.Headers.Location?.OriginalString);
        using var repeated = await PostAsync(staff, schedule, new(fields), form);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        var appointment = await db.Set<GroomingAppointment>().AsNoTracking().SingleAsync(token);
        var result = await db.WebsiteBookingInbox.AsNoTracking().SingleAsync(token);
        Assert.Equal(appointment.Id, result.AppointmentId);
        Assert.Equal(appointment.StartsAtUtc, result.AppointmentStartsAtUtc);
        Assert.NotNull(result.DecisionRevision);
    }

    [Fact]
    public async Task Pickup_order_syncs_and_pos_collects_stock_and_cash_once()
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        await using var local = new LocalAppFactory();
        using var buyer = website.CreateBrowser();
        using var other = website.CreateBrowser();
        await RegisterAndSignInAsync(buyer, "isabel@example.test");
        await RegisterAndSignInAsync(other, "marco@example.test");
        var cashier = await local.CreateEmployeeAsync(LocalRoles.Cashier);
        var manager = await local.CreateEmployeeAsync(LocalRoles.Manager);
        using var staff = local.CreateBrowser();
        using var supervisor = local.CreateBrowser();
        using var staffLogin = await LocalAppFactory.SignInAsync(staff, cashier);
        using var managerLogin = await LocalAppFactory.SignInAsync(supervisor, manager);
        using var opened = await PostAsync(staff, "/CashDrawer/Open", new() { ["openingCash"] = "500" }, "/CashDrawer");
        Assert.Equal(HttpStatusCode.Redirect, opened.StatusCode);
        await using var shopScope = local.Services.CreateAsyncScope();
        var shop = shopScope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var product = new Product { SKU = "QA-MARK-BRUSH", Name = "QA_MARK Pet brush", Price = 100m, IsVisibleOnline = true };
        var batch = new InventoryBatch { ProductId = product.Id, OnHand = 5, Quarantined = 1 };
        shop.AddRange(product, batch, new InventoryStock { ProductId = product.Id, QuantityOnHand = 5 });
        await shop.SaveChangesAsync(token);
        await using var services = SyncServices(local, website);
        using var sync = new Worker(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<Worker>.Instance);
        await sync.SyncOnceAsync(token);
        var homepage = await buyer.GetStringAsync("/", token);
        Assert.Contains("Their best days start here", homepage);
        Assert.Contains(product.Name, homepage);
        using var hero = await buyer.GetAsync("/images/paws-hero.webp", token);
        Assert.Equal(HttpStatusCode.OK, hero.StatusCode);
        Assert.Equal("image/webp", hero.Content.Headers.ContentType?.MediaType);
        using var added = await PostAsync(buyer, "/Cart/Set", new()
        {
            ["productId"] = product.Id.ToString(), ["quantity"] = "2"
        }, "/Shop");
        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        var submission = Guid.NewGuid().ToString();
        var orderFields = new Dictionary<string, string>
        {
            ["Input.SubmissionId"] = submission, ["Input.Phone"] = "09000000000", ["Input.ExpectedTotal"] = "200.00"
        };
        using var created = await PostAsync(buyer, "/Cart/Checkout", new(orderFields), "/Cart");
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var orderPath = created.Headers.Location!.OriginalString;
        var orderId = Guid.Parse(orderPath.Split('/')[^1]);
        using var repeated = await PostAsync(buyer, "/Cart/Checkout", new(orderFields), "/Account");
        Assert.Equal(orderPath, repeated.Headers.Location?.OriginalString);
        using var unauthorized = await other.GetAsync(orderPath, token);
        Assert.Equal(HttpStatusCode.NotFound, unauthorized.StatusCode);
        await sync.SyncOnceAsync(token);
        await sync.SyncOnceAsync(token);
        Assert.Equal(5m, await shop.InventoryStocks.AsNoTracking().Select(item => item.QuantityOnHand).SingleAsync(token));
        Assert.Equal(orderId, await shop.WebsiteOrderInbox.Select(item => item.Id).SingleAsync(token));
        Assert.Contains("Received by shop", await buyer.GetStringAsync(orderPath, token));

        var details = $"/PickupOrders/Details/{orderId}";
        var fields = new Dictionary<string, string> { ["tendered"] = "250.00" };
        product.Price = 105m;
        await shop.SaveChangesAsync(token);
        using var changedPrice = await PostAsync(staff, $"/PickupOrders/Collect/{orderId}", new(fields), details);
        Assert.Equal(HttpStatusCode.OK, changedPrice.StatusCode);
        Assert.Contains("An item price changed", await changedPrice.Content.ReadAsStringAsync(token));
        Assert.False(await shop.Set<RetailSale>().AnyAsync(token));
        Assert.Equal(5m, await shop.InventoryStocks.AsNoTracking().Select(item => item.QuantityOnHand).SingleAsync(token));
        product.Price = 100m;
        await shop.SaveChangesAsync(token);
        using var collected = await PostAsync(staff, $"/PickupOrders/Collect/{orderId}", new(fields), details);
        Assert.Equal(HttpStatusCode.Redirect, collected.StatusCode);
        using var replay = await PostAsync(staff, $"/PickupOrders/Collect/{orderId}", new(fields), "/RetailCheckout");
        Assert.Equal(collected.Headers.Location?.OriginalString, replay.Headers.Location?.OriginalString);
        Assert.Equal(orderId, await shop.Set<RetailSale>().Select(sale => sale.Id).SingleAsync(token));
        Assert.Equal(3m, await shop.InventoryStocks.AsNoTracking().Select(item => item.QuantityOnHand).SingleAsync(token));
        await sync.SyncOnceAsync(token);
        Assert.Contains("Paid and collected", await buyer.GetStringAsync(orderPath, token));

        using var refunded = await PostAsync(supervisor, $"/RetailCheckout/{orderId}/Void", new()
        {
            ["reason"] = "QA return", ["stockVerified"] = "true", ["cashReturned"] = "true"
        }, $"/RetailCheckout/{orderId}");
        Assert.Equal(HttpStatusCode.Redirect, refunded.StatusCode);
        await sync.SyncOnceAsync(token);
        Assert.Contains("Refunded", await buyer.GetStringAsync(orderPath, token));
        Assert.Equal(5m, await shop.InventoryStocks.AsNoTracking().Select(item => item.QuantityOnHand).SingleAsync(token));
        var cashEntries = await shop.Set<CashDrawerEntry>().Where(entry => entry.ReferenceId == orderId)
            .Select(entry => entry.Amount).OrderBy(amount => amount).ToArrayAsync(token);
        Assert.Equal(new[] { -200m, 200m }, cashEntries);
    }

    private static ServiceProvider SyncServices(LocalAppFactory local, WebsiteFactory website) =>
        new ServiceCollection()
            .AddSingleton(website.Services.GetRequiredService<DbContextOptions<CloudDbContext>>())
            .AddSingleton(local.Services.GetRequiredService<DbContextOptions<LocalDbContext>>())
            .AddScoped<CloudDbContext>().AddScoped<LocalDbContext>().BuildServiceProvider();

    private static async Task RegisterAndSignInAsync(HttpClient browser, string email)
    {
        var password = TestEmployee.GeneratePassword();
        using var registered = await PostAsync(browser, "/Account/Register", new()
        {
            ["FirstName"] = "QA_MARK", ["LastName"] = "Customer", ["Email"] = email, ["Password"] = password
        });
        Assert.Equal(HttpStatusCode.Redirect, registered.StatusCode);
        using var signedIn = await PostAsync(browser, "/Account/Login", new() { ["Email"] = email, ["Password"] = password });
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient browser, string path,
        Dictionary<string, string> fields, string? formPath = null)
    {
        fields["__RequestVerificationToken"] = await LocalAppFactory.GetAntiforgeryTokenAsync(browser, formPath ?? path);
        using var form = new FormUrlEncodedContent(fields);
        return await browser.PostAsync(path, form, TestContext.Current.CancellationToken);
    }

    private sealed class WebsiteFactory : WebApplicationFactory<AccountController>
    {
        private readonly string databaseName = Guid.NewGuid().ToString();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:CloudConnection"] = "in-memory test" }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<CloudDbContext>>();
                services.RemoveAll<DbContextOptions<CloudDbContext>>();
                services.RemoveAll<CloudDbContext>();
                services.AddDbContext<CloudDbContext>(options => options.UseInMemoryDatabase(databaseName));
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
            });
        }

        internal HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
    }
}
