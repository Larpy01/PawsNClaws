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
using PawsNClaws.Infastructure.Features;
using PawsNClaws.Infastructure.Features.Customers;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.Local.Controllers;
using PawsNClaws.SyncWorker;
using WebsiteAccountController = PawsNClaws.Web.Controllers.AccountController;

namespace PawsNClaws.IntegrationTests;

public sealed class WebsiteBookingTests
{
    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("2", true)]
    [InlineData("98", true)]
    [InlineData("99", true)]
    [InlineData("100", false)]
    [InlineData("1.5", false)]
    public async Task Cart_quantity_boundaries_apply_to_session_and_rendered_cart(string quantity, bool accepted)
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        using var browser = website.CreateBrowser();
        await using var scope = website.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var product = new WebsiteProduct
        {
            Id = Guid.NewGuid(), Name = "QA_MARK Boundary brush", Price = 100m, AvailableQuantity = 100
        };
        db.WebsiteProducts.Add(product);
        await db.SaveChangesAsync(token);

        using var response = await PostAsync(browser, "/Cart/Set", new()
        {
            ["productId"] = product.Id.ToString(), ["quantity"] = quantity
        }, "/Cart");
        Assert.Equal(accepted ? HttpStatusCode.Redirect : HttpStatusCode.BadRequest, response.StatusCode);
        var cart = await browser.GetStringAsync("/Cart", token);
        if (accepted)
        {
            Assert.Contains(product.Name, cart);
            Assert.Contains($"value=\"{quantity}\"", cart);
        }
        else
            Assert.Contains("Your cart is empty.", cart);
    }

    [Theory]
    [InlineData(98, false)]
    [InlineData(99, true)]
    public async Task Cart_add_applies_the_limit_to_the_combined_quantity(int initialQuantity, bool rejected)
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        using var browser = website.CreateBrowser();
        await using var scope = website.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var product = new WebsiteProduct
        {
            Id = Guid.NewGuid(), Name = "QA_MARK Combined cart quantity", Price = 100m, AvailableQuantity = 100
        };
        db.WebsiteProducts.Add(product);
        await db.SaveChangesAsync(token);

        using var set = await PostAsync(browser, "/Cart/Set", new()
        {
            ["productId"] = product.Id.ToString(), ["quantity"] = initialQuantity.ToString()
        }, "/Cart");
        Assert.Equal(HttpStatusCode.Redirect, set.StatusCode);
        var initialCart = await browser.GetStringAsync("/Cart", token);
        Assert.Contains($"value=\"{initialQuantity}\"", initialCart);

        using var add = await PostAsync(browser, "/Cart/Set", new()
        {
            ["productId"] = product.Id.ToString(), ["quantity"] = "1", ["add"] = "true"
        }, "/Cart");
        Assert.Equal(HttpStatusCode.Redirect, add.StatusCode);
        var finalCart = await browser.GetStringAsync("/Cart", token);
        Assert.Contains(product.Name, finalCart);
        Assert.Contains("value=\"99\"", finalCart);
        Assert.DoesNotContain("value=\"100\"", finalCart);
        if (rejected)
            Assert.Contains("Choose an available quantity and keep the cart to ten different products.", finalCart);
        else
            Assert.DoesNotContain("Choose an available quantity and keep the cart to ten different products.", finalCart);
    }

    [Fact]
    public async Task Customer_can_open_profile_and_settings_from_my_account_and_save_account_changes()
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        using var browser = website.CreateBrowser();
        using var anonymous = await browser.GetAsync("/Account/Profile", token);
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        Assert.Contains("/Account/Login", anonymous.Headers.Location?.OriginalString);
        var password = TestEmployee.GeneratePassword();
        const string oldEmail = "profile-test@example.test";
        const string newEmail = "profile-updated@example.test";
        await RegisterAndSignInAsync(browser, oldEmail, password);

        var overview = await browser.GetStringAsync("/Account", token);
        Assert.Contains("href=\"/Account/Profile\"", overview);
        Assert.Contains("href=\"/Account/Settings\"", overview);
        Assert.Contains("data-page-skeleton hidden", overview);
        Assert.Contains("data-skeleton=\"home\"", overview);
        Assert.Contains("data-skeleton=\"shop\"", overview);
        Assert.Contains("data-skeleton=\"booking\"", overview);
        Assert.Contains("data-skeleton=\"account-settings\"", overview);
        Assert.Contains("data-theme-toggle", overview);
        using var settings = await PostAsync(browser, "/Account/Settings", new()
        {
            ["Theme"] = "Dark", ["TextSize"] = "ExtraLarge", ["HighContrast"] = "true",
            ["UnderlineLinks"] = "true", ["ReduceMotion"] = "true"
        });
        Assert.Equal(HttpStatusCode.Redirect, settings.StatusCode);
        Assert.Contains("data-customer-reduced-motion=\"true\"", await browser.GetStringAsync("/Account/Settings", token));

        var details = new Dictionary<string, string>
        {
            ["Details.FirstName"] = "Jordan", ["Details.LastName"] = "Rivera", ["Details.Email"] = newEmail
        };
        using var rejected = await PostAsync(browser, "/Account/Profile/Details", new(details), "/Account/Profile");
        Assert.Contains("Unable to verify your current password", await rejected.Content.ReadAsStringAsync(token));
        details["Details.CurrentPassword"] = password;
        using var changed = await PostAsync(browser, "/Account/Profile/Details", details, "/Account/Profile");
        Assert.Equal(HttpStatusCode.Redirect, changed.StatusCode);
        Assert.StartsWith("/Account/Login", changed.Headers.Location?.OriginalString);

        using var signedIn = await PostAsync(browser, "/Account/Login", new() { ["Email"] = newEmail, ["Password"] = password });
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
        var profile = await browser.GetStringAsync("/Account/Profile", token);
        Assert.Contains("Jordan", profile);
        Assert.Contains(newEmail, profile);
        Assert.Contains("data-customer-reduced-motion=\"true\"", profile);
        Assert.Contains("data-theme=\"dark\"", profile);
        Assert.Contains("data-text-size=\"extralarge\"", profile);
        Assert.Contains("data-high-contrast=\"true\"", profile);
        Assert.Contains("data-underline-links=\"true\"", profile);

        var newPassword = TestEmployee.GeneratePassword();
        using var changedPassword = await PostAsync(browser, "/Account/Profile/Password", new()
        {
            ["Password.CurrentPassword"] = password, ["Password.NewPassword"] = newPassword,
            ["Password.ConfirmPassword"] = newPassword
        }, "/Account/Profile");
        Assert.Equal(HttpStatusCode.Redirect, changedPassword.StatusCode);
        Assert.StartsWith("/Account/Login", changedPassword.Headers.Location?.OriginalString);
        using var signedInAgain = await PostAsync(browser, "/Account/Login", new() { ["Email"] = newEmail, ["Password"] = newPassword });
        Assert.Equal(HttpStatusCode.Redirect, signedInAgain.StatusCode);

        var signOut = await browser.GetStringAsync("/Account/ConfirmSignOut?fromSettings=true", token);
        Assert.Contains("Stay signed in", signOut);
        Assert.Contains("href=\"/Account/Settings\"", signOut);
        Assert.Contains("data-theme=\"dark\"", await browser.GetStringAsync("/Account/Settings", token));
        using var signedOut = await PostAsync(browser, "/Account/Logout", new(), "/Account/ConfirmSignOut");
        Assert.Equal(HttpStatusCode.Redirect, signedOut.StatusCode);
        var publicPage = await browser.GetStringAsync("/", token);
        Assert.Contains("data-theme=\"system\"", publicPage);
        Assert.DoesNotContain("data-high-contrast=\"true\"", publicPage);
    }

    [Fact]
    public async Task Consented_shop_profile_imports_once_and_reports_connectivity()
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        await using var local = new LocalAppFactory();
        using var buyer = website.CreateBrowser();
        using var staff = local.CreateBrowser();
        var manager = await local.CreateEmployeeAsync(LocalRoles.Manager);
        using var staffLogin = await LocalAppFactory.SignInAsync(staff, manager);
        const string email = "shop-import-qa@example.test";
        await RegisterAndSignInAsync(buyer, email);
        await using var services = SyncServices(local, website);
        using var sync = new Worker(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<Worker>.Instance);
        Assert.Contains("\"online\":false", await staff.GetStringAsync("/SyncStatus", token));
        await sync.SyncOnceAsync(token);

        await using var scope = local.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        Assert.False(await db.Set<CustomerRecord>().AnyAsync(token));
        using var shared = await PostAsync(buyer, "/Account/ShopProfile", new()
        {
            ["ShopProfile.ShareWithShop"] = "true", ["ShopProfile.Phone"] = "09000000001"
        }, "/Account");
        Assert.Equal(HttpStatusCode.Redirect, shared.StatusCode);
        await sync.SyncOnceAsync(token);
        await sync.SyncOnceAsync(token);
        var customer = await db.Set<CustomerRecord>().AsNoTracking().SingleAsync(token);
        Assert.Equal(email, customer.Email);
        Assert.Equal("09000000001", customer.Phone);
        Assert.True(customer.RecordConsent);
        Assert.Contains("\"online\":true", await staff.GetStringAsync("/SyncStatus", token));
    }

    [Fact]
    public async Task Contact_page_and_homepage_show_business_details_and_homepage_serves_hero()
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        using var browser = website.CreateBrowser();
        var contact = await browser.GetStringAsync("/Home/Contact", token);
        var homepage = await browser.GetStringAsync("/", token);
        foreach (var page in new[] { contact, homepage })
        {
            Assert.Contains("V. Mapa St", page);
            Assert.Contains("mailto:pawsnclaws@gmail.com", page);
            Assert.Contains("tel:09776554576", page);
        }
        Assert.Contains("alt=\"A smiling golden retriever\"", homepage);
        using var hero = await browser.GetAsync("/images/paws-hero.webp", token);
        hero.EnsureSuccessStatusCode();
        Assert.Equal("image/webp", hero.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Cookie_notice_can_be_dismissed_and_restored()
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        using var browser = website.CreateBrowser();
        Assert.Contains("Dismiss notice", await browser.GetStringAsync("/Home/Cookies", token));

        using var dismissed = await PostAsync(browser, "/Home/CookieNotice", new()
        {
            ["dismiss"] = "true", ["returnUrl"] = "/Home/Cookies"
        }, "/Home/Cookies");
        Assert.Equal(HttpStatusCode.Redirect, dismissed.StatusCode);
        Assert.DoesNotContain("Dismiss notice", await browser.GetStringAsync("/Home/Cookies", token));

        using var restored = await PostAsync(browser, "/Home/CookieNotice", new(), "/Home/Cookies");
        Assert.Equal(HttpStatusCode.Redirect, restored.StatusCode);
        Assert.Contains("Dismiss notice", await browser.GetStringAsync("/Home/Cookies", token));
    }

    [Fact]
    public async Task Registration_requires_adult_confirmation_and_acceptance_of_terms()
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        using var browser = website.CreateBrowser();
        var fields = new Dictionary<string, string>
        {
            ["FirstName"] = "QA_MARK", ["LastName"] = "Customer",
            ["Email"] = "privacy-qa@example.test", ["Password"] = TestEmployee.GeneratePassword()
        };
        using var rejected = await PostAsync(browser, "/Account/Register", new(fields));
        var page = await rejected.Content.ReadAsStringAsync(token);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.Contains("An adult aged 18 or older must create the account.", page);
        Assert.Contains("Accept the terms of service to create an account.", page);

        fields["IsAdult"] = "true";
        fields["AcceptTerms"] = "true";
        using var accepted = await PostAsync(browser, "/Account/Register", new(fields));
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        await using var scope = website.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var customer = await db.Customers.SingleAsync(token);
        Assert.NotNull(customer.TermsAcceptedAtUtc);
        Assert.Equal(PawsNClaws.Web.Services.CustomerPortal.TermsVersion, customer.TermsVersion);
    }

    [Fact]
    public async Task Duplicate_registration_shows_one_validation_message()
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        using var browser = website.CreateBrowser();
        var fields = new Dictionary<string, string>
        {
            ["FirstName"] = "QA", ["LastName"] = "Customer",
            ["Email"] = "duplicate-registration@example.test",
            ["Password"] = TestEmployee.GeneratePassword(),
            ["IsAdult"] = "true", ["AcceptTerms"] = "true"
        };

        using var accepted = await PostAsync(browser, "/Account/Register", new(fields));
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);

        using var duplicate = await PostAsync(browser, "/Account/Register", new(fields));
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        var page = await duplicate.Content.ReadAsStringAsync(token);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(page,
            "This email cannot be used to create an account\\. If you already registered, sign in\\."));

        fields["Email"] = "different-registration@example.test";
        fields["FirstName"] = "qa Middle";
        fields["LastName"] = "customer";
        using var sameName = await PostAsync(browser, "/Account/Register", new(fields));
        Assert.Equal(HttpStatusCode.OK, sameName.StatusCode);
        Assert.Contains("Unable to register with these details.", await sameName.Content.ReadAsStringAsync(token));
        await using var scope = website.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        Assert.Equal(1, await db.Customers.CountAsync(token));
        Assert.Equal(1, await db.Users.CountAsync(token));
    }

    [Fact]
    public void Matching_local_pets_query_translates_to_sql_server()
    {
        using var db = new LocalDbContext(new DbContextOptionsBuilder<LocalDbContext>()
            .UseSqlServer("Server=localhost;Database=QueryTranslationOnly;Integrated Security=True").Options);
        var controller = new OnlineBookingsController(db, new CustomerRecords(db), new WorkspaceRecords(db));
        var request = new WebsiteBookingInboxItem { Phone = "09000000000", PetName = "Mochi", PetSpecies = "Dog" };

        var sql = controller.MatchingPets(request).Take(50).ToQueryString();
        Assert.Contains("SELECT TOP(", sql);
        Assert.Contains("ORDER BY", sql);
        Assert.Contains("[Phone] =", sql);
        Assert.Contains("[Name] =", sql);
        Assert.Contains("[Species] =", sql);
    }

    [Fact]
    public async Task Storefront_selects_breeds_by_species_and_keeps_an_existing_custom_breed()
    {
        var token = TestContext.Current.CancellationToken;
        await using var website = new WebsiteFactory();
        using var customer = website.CreateBrowser();
        await RegisterAndSignInAsync(customer, "breeds@example.test");

        const string path = "/Account/Pet";
        var page = await customer.GetStringAsync(path, token);
        Assert.Contains("<select", page);
        Assert.Contains("data-species=\"Cat\"", page);
        Assert.Contains("data-species=\"Dog\"", page);
        var filter = System.Text.RegularExpressions.Regex.Match(page, "src=\"(?<src>/js/pet-breeds[^\"]+)\"");
        Assert.True(filter.Success);
        Assert.Contains("filterBreeds", await customer.GetStringAsync(filter.Groups["src"].Value, token));

        var fields = new Dictionary<string, string> { ["Name"] = "QA_MARK Max", ["Species"] = "Dog", ["Breed"] = "Persian" };
        using var mismatch = await PostAsync(customer, path, fields);
        Assert.Contains("Choose a breed for the selected species.", await mismatch.Content.ReadAsStringAsync(token));
        await using var scope = website.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        Assert.False(await db.WebsitePets.AnyAsync(token));

        fields["Breed"] = "Aspin";
        using var saved = await PostAsync(customer, path, fields);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        var pet = await db.WebsitePets.SingleAsync(token);
        Assert.Equal("Aspin", pet.Breed);
        pet.Breed = "Custom terrier";
        await db.SaveChangesAsync(token);

        var edit = $"{path}/{pet.Id}";
        Assert.Contains("data-recorded-breed", await customer.GetStringAsync(edit, token));
        fields["Breed"] = pet.Breed;
        fields["Name"] = "QA_MARK Maxine";
        using var retained = await PostAsync(customer, edit, fields);
        Assert.Equal(HttpStatusCode.Redirect, retained.StatusCode);
        fields["Species"] = "Cat";
        using var invalid = await PostAsync(customer, edit, fields);
        Assert.Contains("Choose a breed for the selected species.", await invalid.Content.ReadAsStringAsync(token));
        await db.Entry(pet).ReloadAsync(token);
        Assert.Equal("QA_MARK Maxine", pet.Name);
        Assert.Equal("Custom terrier", pet.Breed);
        Assert.Equal("Dog", pet.Species);
    }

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
        var cancelledAppointment = await first.GetStringAsync("/Account", token);
        Assert.Contains("Appointment cancelled", cancelledAppointment);
        Assert.Contains("QA test cancellation", cancelledAppointment);

        request["Input.SubmissionId"] = Guid.NewGuid().ToString();
        using var pendingRequest = await PostAsync(first, "/Book", new(request));
        Assert.Equal(HttpStatusCode.Redirect, pendingRequest.StatusCode);
        await sync.SyncOnceAsync(token);
        var pendingId = await shop.WebsiteBookingInbox.Where(item => item.Id != inbox.Id).Select(item => item.Id).SingleAsync(token);
        var pendingPath = $"/OnlineBookings/Confirm/{pendingId}";
        var cancelPath = $"/OnlineBookings/Cancel/{pendingId}";
        using var missingReason = await PostAsync(staff, cancelPath, new(), pendingPath);
        Assert.Contains("Enter a reason for cancelling", await missingReason.Content.ReadAsStringAsync(token));
        Assert.False(await shop.WebsiteBookingInbox.Where(item => item.Id == pendingId).Select(item => item.RequestCancelled).SingleAsync(token));

        const string reason = "The shop is closed that day.";
        using var pendingCancellation = await PostAsync(staff, cancelPath, new() { ["reason"] = reason }, pendingPath);
        Assert.Equal(pendingPath, pendingCancellation.Headers.Location?.OriginalString);
        Assert.DoesNotContain(reason, await first.GetStringAsync("/Account", token));
        await sync.SyncOnceAsync(token);
        var cancelledRequest = await first.GetStringAsync("/Account", token);
        Assert.Contains("Request cancelled", cancelledRequest);
        Assert.Contains(reason, cancelledRequest);
        Assert.DoesNotContain(reason, await second.GetStringAsync("/Account", token));
        Assert.Null(await shop.WebsiteBookingInbox.Where(item => item.Id == pendingId).Select(item => item.AppointmentId).SingleAsync(token));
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

        var cancel = $"/OnlineBookings/Cancel/{inbox.Id}";
        var cancellation = new Dictionary<string, string>
        {
            ["revision"] = result.DecisionRevision.ToString()!, ["reason"] = "The groomer is unavailable."
        };
        using var deniedCancellation = await PostAsync(readOnlyStaff, cancel, new(cancellation), "/CashDrawer");
        Assert.Contains("/Account/AccessDenied", deniedCancellation.Headers.Location?.OriginalString);
        Assert.Contains("Manage request", await staff.GetStringAsync("/OnlineBookings", token));
        using var cancelled = await PostAsync(staff, cancel, new(cancellation), process);
        Assert.Equal(process, cancelled.Headers.Location?.OriginalString);
        var closed = await db.WebsiteBookingInbox.AsNoTracking().SingleAsync(token);
        Assert.True(closed.RequestCancelled);
        Assert.True(closed.AppointmentCancelled);
        Assert.Equal(cancellation["reason"], closed.CancellationReason);
        Assert.NotNull(await db.Set<GroomingAppointment>().Select(item => item.CancelledAtUtc).SingleAsync(token));
        using var reopen = await PostAsync(staff, schedule, new(fields), form);
        Assert.Contains("This online request has been cancelled.", await reopen.Content.ReadAsStringAsync(token));
        Assert.Single(await db.Set<GroomingAppointment>().ToListAsync(token));
    }

    [Fact]
    public void Pickup_submission_displays_Manila_time_and_flags_legacy_orders()
    {
        Assert.Equal("Not recorded", PawsNClaws.Local.Models.PhilippineDateTime.FormatSubmission(default));
        Assert.Equal("12/14/2026 01:30 AM", PawsNClaws.Local.Models.PhilippineDateTime.FormatSubmission(
            new DateTime(2026, 12, 13, 17, 30, 0, DateTimeKind.Unspecified)));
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
        var batch = new InventoryBatch { ProductId = product.Id, OnHand = 105, Quarantined = 1 };
        var expiredBatch = new InventoryBatch
        {
            ProductId = product.Id, OnHand = 4, ExpiryDate = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8)).AddDays(-1)
        };
        const decimal startingStock = 109m;
        shop.AddRange(product, batch, expiredBatch, new InventoryStock { ProductId = product.Id, QuantityOnHand = startingStock });
        await shop.SaveChangesAsync(token);
        await using var services = SyncServices(local, website);
        using var sync = new Worker(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<Worker>.Instance);
        await sync.SyncOnceAsync(token);
        using var homepageResponse = await buyer.GetAsync("/", token);
        homepageResponse.EnsureSuccessStatusCode();
        Assert.True(homepageResponse.Headers.CacheControl?.NoStore);
        var homepage = await homepageResponse.Content.ReadAsStringAsync(token);
        var stylesheet = System.Text.RegularExpressions.Regex.Match(homepage, "href=\"([^\"]*/css/site[^\"]*\\.css[^\"]*)\"");
        Assert.True(stylesheet.Success);
        using var asset = await buyer.GetAsync(WebUtility.HtmlDecode(stylesheet.Groups[1].Value), token);
        asset.EnsureSuccessStatusCode();
        Assert.True(asset.Headers.CacheControl?.Extensions.Any(extension => extension.Name == "immutable") == true,
            $"Stylesheet {stylesheet.Groups[1].Value} returned Cache-Control {asset.Headers.CacheControl}.");
        Assert.Contains("Their best days start here", homepage);
        Assert.Contains("data-featured-products-url=", homepage);
        Assert.DoesNotContain(product.Name, homepage);
        using var featured = await buyer.GetAsync("/Home/FeaturedProducts", token);
        featured.EnsureSuccessStatusCode();
        Assert.True(featured.Headers.CacheControl?.NoStore);
        Assert.Contains(product.Name, await featured.Content.ReadAsStringAsync(token));
        var shopPage = await buyer.GetStringAsync("/Shop", token);
        Assert.Contains("104 units in stock", shopPage);
        Assert.Contains("max=\"99\"", shopPage);
        using var added = await PostAsync(buyer, "/Cart/Set", new()
        {
            ["productId"] = product.Id.ToString(), ["quantity"] = "2"
        }, "/Shop");
        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        Assert.Contains("104 in stock", await buyer.GetStringAsync("/Cart", token));
        var submission = Guid.NewGuid().ToString();
        var orderFields = new Dictionary<string, string>
        {
            ["Input.SubmissionId"] = submission, ["Input.Phone"] = "09000000000"
        };
        using var bypass = await PostAsync(buyer, "/Cart/Checkout", new(orderFields), "/Cart");
        Assert.Equal("/Cart", bypass.Headers.Location?.OriginalString);
        using var reviewed = await PostAsync(buyer, "/Cart/Review", new(orderFields), "/Cart");
        reviewed.EnsureSuccessStatusCode();
        var reviewHtml = await reviewed.Content.ReadAsStringAsync(token);
        Assert.Contains("Total due at pickup", reviewHtml);
        Assert.Contains("09000000000", reviewHtml);
        Assert.Contains(product.Name, reviewHtml);
        Assert.Contains("Back to cart", reviewHtml);
        await using var websiteScope = website.Services.CreateAsyncScope();
        Assert.False(await websiteScope.ServiceProvider.GetRequiredService<CloudDbContext>().WebsiteOrders.AnyAsync(token));
        var confirmFields = PickupConfirmationFields(reviewHtml);
        using var crossAccount = await PostAsync(other, "/Cart/Checkout", new(confirmFields), "/Account");
        Assert.Equal("/Cart", crossAccount.Headers.Location?.OriginalString);
        using var quantityChanged = await PostAsync(buyer, "/Cart/Set", new()
        {
            ["productId"] = product.Id.ToString(), ["quantity"] = "3"
        }, "/Cart");
        Assert.Equal(HttpStatusCode.Redirect, quantityChanged.StatusCode);
        using var staleReview = await PostAsync(buyer, "/Cart/Checkout", new(confirmFields), "/Cart");
        Assert.Contains("Your cart or prices changed", await staleReview.Content.ReadAsStringAsync(token));
        using var removed = await PostAsync(buyer, "/Cart/Remove", new() { ["productId"] = product.Id.ToString() }, "/Cart");
        Assert.Equal(HttpStatusCode.Redirect, removed.StatusCode);
        using var emptyCartReview = await PostAsync(buyer, "/Cart/Checkout", new(confirmFields), "/Account");
        Assert.Equal(HttpStatusCode.OK, emptyCartReview.StatusCode);
        var emptyCartHtml = await emptyCartReview.Content.ReadAsStringAsync(token);
        Assert.Contains("Your cart is empty.", emptyCartHtml);
        Assert.Contains("Your cart changed after review. Add products and review the order again.", emptyCartHtml);
        Assert.False(await websiteScope.ServiceProvider.GetRequiredService<CloudDbContext>().WebsiteOrders.AnyAsync(token));
        using var quantityRestored = await PostAsync(buyer, "/Cart/Set", new()
        {
            ["productId"] = product.Id.ToString(), ["quantity"] = "2"
        }, "/Shop");
        Assert.Equal(HttpStatusCode.Redirect, quantityRestored.StatusCode);
        var beforeCheckout = DateTime.UtcNow;
        using var created = await PostAsync(buyer, "/Cart/Checkout", new(confirmFields), "/Cart");
        var submittedUtc = await websiteScope.ServiceProvider.GetRequiredService<CloudDbContext>().WebsiteOrders
            .AsNoTracking().Select(order => order.SubmittedAtUtc).SingleAsync(token);
        Assert.InRange(submittedUtc, beforeCheckout, DateTime.UtcNow);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var orderPath = created.Headers.Location!.OriginalString;
        var orderId = Guid.Parse(orderPath.Split('/')[^1]);
        using var repeated = await PostAsync(buyer, "/Cart/Checkout", new(confirmFields), "/Account");
        Assert.Equal(orderPath, repeated.Headers.Location?.OriginalString);
        using var unauthorized = await other.GetAsync(orderPath, token);
        Assert.Equal(HttpStatusCode.NotFound, unauthorized.StatusCode);
        await sync.SyncOnceAsync(token);
        await sync.SyncOnceAsync(token);
        Assert.Equal(startingStock, await shop.InventoryStocks.AsNoTracking().Select(item => item.QuantityOnHand).SingleAsync(token));
        var received = await shop.WebsiteOrderInbox.AsNoTracking().SingleAsync(token);
        Assert.Equal(orderId, received.Id);
        Assert.Equal(submittedUtc, received.SubmittedAtUtc);
        Assert.Contains(PawsNClaws.Local.Models.PhilippineDateTime.FormatUtc(submittedUtc),
            await staff.GetStringAsync("/PickupOrders", token));
        Assert.Contains("Received by shop", await buyer.GetStringAsync(orderPath, token));

        var details = $"/PickupOrders/Details/{orderId}";
        var editor = await staff.GetStringAsync(details, token);
        var reviewPath = $"/RetailCheckout/Pickup/{orderId}";
        Assert.Contains(reviewPath, editor);
        Assert.Contains("retail-cart-lines", editor);
        Assert.DoesNotContain("name=\"tendered\"", editor);
        var selection = new Dictionary<string, string>
        {
            ["lines[0].ProductId"] = product.Id.ToString(), ["lines[0].Quantity"] = "1", ["expectedTotal"] = "100"
        };
        using var preview = await PostAsync(staff, reviewPath, new(selection), details);
        var payment = await preview.Content.ReadAsStringAsync(token);
        var paymentPath = reviewPath + "/Payment";
        Assert.Contains(paymentPath, payment);
        Assert.Contains("retail-cash-presets", payment);
        var review = System.Text.RegularExpressions.Regex.Match(payment, "name=\"review\" value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(review);
        Assert.Equal(200m, await shop.WebsiteOrderInbox.AsNoTracking().Select(order => order.Total).SingleAsync(token));
        var fields = new Dictionary<string, string> { ["tendered"] = "250.00", ["review"] = review, ["paymentMethod"] = "Cash" };
        using var invalid = await PostAsync(staff, paymentPath, new(fields) { ["review"] = "broken" }, details);
        Assert.Contains("expired or is invalid", await invalid.Content.ReadAsStringAsync(token));
        product.Price = 105m;
        await shop.SaveChangesAsync(token);
        using var changedPrice = await PostAsync(staff, paymentPath, new(fields), details);
        Assert.Equal(HttpStatusCode.OK, changedPrice.StatusCode);
        Assert.Contains("An item price changed", await changedPrice.Content.ReadAsStringAsync(token));
        Assert.False(await shop.Set<RetailSale>().AnyAsync(token));
        Assert.Equal(startingStock, await shop.InventoryStocks.AsNoTracking().Select(item => item.QuantityOnHand).SingleAsync(token));
        product.Price = 100m;
        await shop.SaveChangesAsync(token);
        using var collected = await PostAsync(staff, paymentPath, new(fields), details);
        Assert.Equal(HttpStatusCode.Redirect, collected.StatusCode);
        Assert.Equal($"/RetailCheckout/{orderId}/Receipt", collected.Headers.Location?.OriginalString);
        using var replay = await PostAsync(staff, paymentPath, new(fields), "/RetailCheckout");
        Assert.Equal(collected.Headers.Location?.OriginalString, replay.Headers.Location?.OriginalString);
        Assert.Equal(orderId, await shop.Set<RetailSale>().Select(sale => sale.Id).SingleAsync(token));
        Assert.Equal(startingStock - 1m, await shop.InventoryStocks.AsNoTracking().Select(item => item.QuantityOnHand).SingleAsync(token));
        await sync.SyncOnceAsync(token);
        Assert.Contains("Paid and collected", await buyer.GetStringAsync(orderPath, token));
        Assert.Equal(100m, await websiteScope.ServiceProvider.GetRequiredService<CloudDbContext>().WebsiteOrders
            .AsNoTracking().Select(order => order.Total).SingleAsync(token));
        Assert.Contains("103 units in stock", await buyer.GetStringAsync("/Shop?query=brush", token));

        using var refunded = await PostAsync(supervisor, $"/RetailCheckout/{orderId}/Void", new()
        {
            ["reason"] = "QA return", ["stockVerified"] = "true", ["cashReturned"] = "true"
        }, $"/RetailCheckout/{orderId}");
        Assert.Equal(HttpStatusCode.Redirect, refunded.StatusCode);
        await sync.SyncOnceAsync(token);
        Assert.Contains("Refunded", await buyer.GetStringAsync(orderPath, token));
        Assert.Equal(startingStock, await shop.InventoryStocks.AsNoTracking().Select(item => item.QuantityOnHand).SingleAsync(token));
        var cashEntries = await shop.Set<CashDrawerEntry>().Where(entry => entry.ReferenceId == orderId)
            .Select(entry => entry.Amount).OrderBy(amount => amount).ToArrayAsync(token);
        Assert.Equal(new[] { -100m, 100m }, cashEntries);

        var movementCount = await shop.InventoryMovements.CountAsync(token);
        using var addedAgain = await PostAsync(buyer, "/Cart/Set", new()
        {
            ["productId"] = product.Id.ToString(), ["quantity"] = "2"
        }, "/Shop");
        Assert.Equal(HttpStatusCode.Redirect, addedAgain.StatusCode);
        orderFields["Input.SubmissionId"] = Guid.NewGuid().ToString();
        using var secondReview = await PostAsync(buyer, "/Cart/Review", orderFields, "/Cart");
        secondReview.EnsureSuccessStatusCode();
        var secondConfirmation = PickupConfirmationFields(await secondReview.Content.ReadAsStringAsync(token));
        using var secondOrder = await PostAsync(buyer, "/Cart/Checkout", secondConfirmation, "/Cart");
        Assert.Equal(HttpStatusCode.Redirect, secondOrder.StatusCode);
        var declinedOrderPath = secondOrder.Headers.Location!.OriginalString;
        var declinedOrderId = Guid.Parse(declinedOrderPath.Split('/')[^1]);
        await sync.SyncOnceAsync(token);

        var declinePath = $"/PickupOrders/Decline/{declinedOrderId}";
        var declineDetails = $"/PickupOrders/Details/{declinedOrderId}";
        const string declineReason = "The item is no longer available for pickup.";
        using var declined = await PostAsync(staff, declinePath, new() { ["note"] = declineReason }, declineDetails);
        Assert.Equal(declineDetails, declined.Headers.Location?.OriginalString);
        using var repeatedDecline = await PostAsync(staff, declinePath, new() { ["note"] = declineReason }, "/CashDrawer");
        Assert.Equal(declineDetails, repeatedDecline.Headers.Location?.OriginalString);
        using var declinedCollection = await PostAsync(staff, $"/RetailCheckout/Pickup/{declinedOrderId}", new(selection), "/CashDrawer");
        Assert.Equal(HttpStatusCode.OK, declinedCollection.StatusCode);
        Assert.Contains("This pickup order has already been processed.", await declinedCollection.Content.ReadAsStringAsync(token));
        await sync.SyncOnceAsync(token);

        var declinedHtml = await buyer.GetStringAsync(declinedOrderPath, token);
        Assert.Contains("Declined", declinedHtml);
        Assert.Contains(declineReason, declinedHtml);
        Assert.False(await shop.Set<RetailSale>().AnyAsync(sale => sale.Id == declinedOrderId, token));
        Assert.False(await shop.Set<CashDrawerEntry>().AnyAsync(entry => entry.ReferenceId == declinedOrderId, token));
        Assert.Equal(movementCount, await shop.InventoryMovements.CountAsync(token));
        Assert.Equal(startingStock, await shop.InventoryStocks.AsNoTracking().Select(item => item.QuantityOnHand).SingleAsync(token));
    }

    [Fact]
    public async Task Pickup_order_replacement_uses_only_reviewed_stock_and_records_online_reference()
    {
        var token = TestContext.Current.CancellationToken;
        await using var local = new LocalAppFactory();
        var cashier = await local.CreateEmployeeAsync(LocalRoles.Cashier);
        using var staff = local.CreateBrowser();
        using var session = await LocalAppFactory.SignInAsync(staff, cashier);
        await using var scope = local.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var product = new Product { SKU = "REPLACEMENT", Name = "New brush", Price = 55m };
        var original = new WebsiteOrderLine(Guid.NewGuid(), "Discontinued brush", 1, 90m);
        var order = new WebsiteOrderInboxItem
        {
            Id = Guid.NewGuid(), Total = original.UnitPrice, SubmittedAtUtc = DateTime.UtcNow,
            ItemsJson = System.Text.Json.JsonSerializer.Serialize(new[] { original })
        };
        db.AddRange(order, product, new InventoryBatch { ProductId = product.Id, OnHand = 3 },
            new InventoryStock { ProductId = product.Id, QuantityOnHand = 3 });
        await db.SaveChangesAsync(token);

        var details = $"/PickupOrders/Details/{order.Id}";
        var path = $"/RetailCheckout/Pickup/{order.Id}";
        Assert.Contains("Unavailable", await staff.GetStringAsync(details, token));
        var selection = new Dictionary<string, string>
        {
            ["lines[0].ProductId"] = product.Id.ToString(), ["lines[0].Quantity"] = "4"
        };
        using var invalid = await PostAsync(staff, path, new(selection), details);
        Assert.Contains("usable stock", await invalid.Content.ReadAsStringAsync(token));
        selection["lines[0].Quantity"] = "2";
        using var valid = await PostAsync(staff, path, selection, details);
        var payment = await valid.Content.ReadAsStringAsync(token);
        Assert.Contains(product.Name, payment);
        Assert.DoesNotContain(original.Name, payment);
        var review = System.Text.RegularExpressions.Regex.Match(payment, "name=\"review\" value=\"([^\"]+)\"").Groups[1].Value;
        using var paid = await PostAsync(staff, path + "/Payment", new()
        {
            ["review"] = review, ["tendered"] = "110.00", ["paymentMethod"] = "Online",
            ["onlinePaymentReference"] = "PAID-881122", ["lines[0].ProductId"] = original.ProductId.ToString()
        }, details);
        Assert.Equal($"/RetailCheckout/{order.Id}/Receipt", paid.Headers.Location?.OriginalString);
        Assert.Contains("PAID-881122", await staff.GetStringAsync(paid.Headers.Location!, token));
        Assert.False(await db.Set<CashDrawerEntry>().AnyAsync(token));
        Assert.Equal(1m, await db.InventoryStocks.AsNoTracking().Select(stock => stock.QuantityOnHand).SingleAsync(token));
        var settled = await db.WebsiteOrderInbox.AsNoTracking().SingleAsync(token);
        Assert.Equal(110m, settled.Total);
        Assert.Contains(product.Name, settled.ItemsJson);
        Assert.DoesNotContain(original.Name, settled.ItemsJson);
    }

    private static Dictionary<string, string> PickupConfirmationFields(string reviewHtml)
    {
        var confirmation = System.Text.RegularExpressions.Regex.Match(reviewHtml, "name=\"confirmation\" value=\"([^\"]+)\"");
        Assert.True(confirmation.Success);
        return new() { ["confirmation"] = WebUtility.HtmlDecode(confirmation.Groups[1].Value) };
    }

    private static ServiceProvider SyncServices(LocalAppFactory local, WebsiteFactory website) =>
        new ServiceCollection()
            .AddSingleton(website.Services.GetRequiredService<DbContextOptions<CloudDbContext>>())
            .AddSingleton(local.Services.GetRequiredService<DbContextOptions<LocalDbContext>>())
            .AddScoped<CloudDbContext>().AddScoped<LocalDbContext>().BuildServiceProvider();

    private static async Task RegisterAndSignInAsync(HttpClient browser, string email, string? password = null)
    {
        password ??= TestEmployee.GeneratePassword();
        using var registered = await PostAsync(browser, "/Account/Register", new()
        {
            ["FirstName"] = "QA_MARK", ["LastName"] = email.Split('@')[0], ["Email"] = email, ["Password"] = password,
            ["IsAdult"] = "true", ["AcceptTerms"] = "true"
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

    private sealed class WebsiteFactory : WebApplicationFactory<WebsiteAccountController>
    {
        private readonly string databaseName = Guid.NewGuid().ToString();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:CloudConnection"] = "in-memory test",
                    // Verify published caching headers against the test host's build manifest.
                    ["EnableStaticAssetsDevelopmentCaching"] = "true"
                }));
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
