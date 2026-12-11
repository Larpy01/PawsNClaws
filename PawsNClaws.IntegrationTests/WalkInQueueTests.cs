using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Identity.Local;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.IntegrationTests;

public sealed class WalkInQueueTests(LocalAppFactory app) : IClassFixture<LocalAppFactory>
{
    [Fact]
    public async Task Walk_in_registration_returns_with_the_new_pet_selected_for_queue_confirmation()
    {
        var token = TestContext.Current.CancellationToken;
        var cashier = await app.CreateEmployeeAsync(LocalRoles.Cashier);
        using var browser = app.CreateBrowser();
        using var login = await LocalAppFactory.SignInAsync(browser, cashier);
        const string queuePath = "/WalkInQueue";
        var queuePage = await browser.GetStringAsync(queuePath, token);
        Assert.Contains("data-walk-in-open", queuePage);
        Assert.Contains("walk-in-entry-dialog", queuePage);
        Assert.Contains("Register a new customer", queuePage);
        const string customerPath = "/Customers/New?fromWalkIn=true";
        using var registration = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await LocalAppFactory.GetAntiforgeryTokenAsync(browser, customerPath),
            ["fromWalkIn"] = "true", ["FirstName"] = "WalkIn", ["LastName"] = "RegressionRecord"
        });
        using var registered = await browser.PostAsync(customerPath, registration, token);
        Assert.Equal(HttpStatusCode.Redirect, registered.StatusCode);
        var petPath = registered.Headers.Location?.ToString();
        Assert.Contains("/Pets/New?fromWalkIn=True", petPath, StringComparison.OrdinalIgnoreCase);
        var customerMatch = await browser.GetStringAsync($"{queuePath}/Matches?query=RegressionRecord", token);
        Assert.Contains("WalkIn RegressionRecord", customerMatch);
        Assert.Contains("ownerId=", customerMatch);
        var petForm = await browser.GetStringAsync(petPath, token);
        Assert.Matches("""<select[^>]*\bid="Breed"[^>]*>""", petForm);
        Assert.DoesNotContain("pet-breed-picker", petForm);
        Assert.Contains("Save pet and return to queue", petForm);
        using var pet = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await LocalAppFactory.GetAntiforgeryTokenAsync(browser, petPath!),
            ["fromWalkIn"] = "true", ["Name"] = "Walk-in Beagle", ["Species"] = "Dog", ["Breed"] = "Beagle"
        });
        using var petSaved = await browser.PostAsync(petPath, pet, token);
        Assert.Equal(HttpStatusCode.Redirect, petSaved.StatusCode);
        var selector = petSaved.Headers.Location?.ToString();
        Assert.StartsWith($"{queuePath}?", selector);
        var selectedPet = System.Text.RegularExpressions.Regex.Match(selector!, "selectedPetId=([a-f0-9-]+)").Groups[1].Value;
        Assert.NotEmpty(selectedPet);
        var selectionPage = await browser.GetStringAsync(selector, token);
        Assert.Contains($"value=\"{selectedPet}\" selected=\"selected\"", selectionPage);

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var petId = Guid.Parse(selectedPet);
        Assert.False(await db.Set<WalkInEntry>().AnyAsync(x => x.PetId == petId, token));
        using var entry = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await LocalAppFactory.GetAntiforgeryTokenAsync(browser, selector!),
            ["petId"] = selectedPet
        });
        using var queued = await browser.PostAsync($"{queuePath}/Add", entry, token);
        Assert.Equal(HttpStatusCode.Redirect, queued.StatusCode);
        Assert.Contains("Pet added to the walk-in queue.", await browser.GetStringAsync(queuePath, token));
        Assert.True(await db.Set<WalkInEntry>().AnyAsync(x => x.PetId == petId, token));
    }

    [Fact]
    public async Task Cashier_calls_in_arrival_order_and_manager_override_keeps_an_audit_reason()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var owner = new CustomerRecord { FirstName = "Alex", LastName = "Reyes" };
        var first = new PetRecord { CustomerId = owner.Id, Name = "Poppy", Species = "Dog" };
        var second = new PetRecord { CustomerId = owner.Id, Name = "Pip", Species = "Cat" };
        var cashier = await app.CreateEmployeeAsync(LocalRoles.Cashier);
        var manager = await app.CreateEmployeeAsync(LocalRoles.Manager);
        var arrived = DateTime.UtcNow.AddMinutes(-5);
        var early = new WalkInEntry { PetId = first.Id, AddedBy = cashier.Id, ArrivedAtUtc = arrived };
        var late = new WalkInEntry { PetId = second.Id, AddedBy = cashier.Id, ArrivedAtUtc = arrived.AddMinutes(1) };
        db.AddRange(owner, first, second, early, late);
        await db.SaveChangesAsync(token);

        using var cashierBrowser = app.CreateBrowser();
        using var cashierLogin = await LocalAppFactory.SignInAsync(cashierBrowser, cashier);
        using var managerBrowser = app.CreateBrowser();
        using var managerLogin = await LocalAppFactory.SignInAsync(managerBrowser, manager);
        const string path = "/WalkInQueue";
        var queuePage = await cashierBrowser.GetStringAsync($"{path}?query=Poppy", token);
        Assert.Contains("Add to queue", queuePage);
        Assert.Contains(first.Id.ToString(), queuePage);
        var fragment = await cashierBrowser.GetStringAsync($"{path}/Board", token);
        Assert.Contains("data-wait-since=", fragment);
        Assert.DoesNotContain("walk-in-search", fragment);
        var petMatches = await cashierBrowser.GetStringAsync("/Workspace/Pets?query=Reyes", token);
        Assert.Contains(first.Id.ToString(), petMatches);
        Assert.Contains(second.Id.ToString(), petMatches);
        async Task<string> CallAsync(HttpClient browser, WalkInEntry entry, string reason)
        {
            using var body = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = await LocalAppFactory.GetAntiforgeryTokenAsync(browser, path),
                ["revision"] = entry.Revision.ToString(), ["reason"] = reason
            });
            using var response = await browser.PostAsync($"{path}/{entry.Id}/Call", body, token);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            return await browser.GetStringAsync(path, token);
        }

        Assert.Contains("Call the first pet", await CallAsync(cashierBrowser, late, "Priority"));
        Assert.Contains("Enter a reason", await CallAsync(managerBrowser, late, ""));
        Assert.Contains("Priority reason: Appointment correction", await CallAsync(managerBrowser, late, "Appointment correction"));
        Assert.Contains("Pet marked as called", await CallAsync(cashierBrowser, early, ""));
        var saved = await db.Set<WalkInEntry>().AsNoTracking().SingleAsync(x => x.Id == late.Id, token);
        Assert.Equal(manager.Id, saved.CalledBy);
        Assert.Equal("Appointment correction", saved.PriorityReason);
    }
}
