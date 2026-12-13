using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Cloud;
using PawsNClaws.Infastructure.Persistence.Local;
using PawsNClaws.SyncWorker;

namespace PawsNClaws.IntegrationTests;

public sealed class BookingPushTests
{
    [Fact]
    public async Task Published_confirmation_and_cancellation_queue_once_and_skip_superseded_delivery()
    {
        var token = TestContext.Current.CancellationToken;
        var options = Settings();
        await using var provider = ServiceProvider(options);
        var (customerId, bookingId) = await SeedAsync(provider, optedIn: true, token);

        var worker = new Worker(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<Worker>.Instance);
        await worker.SyncOnceAsync(token);
        await worker.SyncOnceAsync(token);
        await using (var scope = provider.CreateAsyncScope())
        {
            var cloud = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
            var local = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
            var booking = await cloud.WebsiteGroomingRequests.SingleAsync(token);
            var pending = await cloud.WebsiteBookingPushes.SingleAsync(token);
            Assert.Equal(WebsiteBookingPushKind.Confirmed, pending.Kind);
            Assert.Equal(booking.AppointmentStartsAtUtc, pending.ExpiresAtUtc);
            var decision = await local.WebsiteBookingInbox.SingleAsync(token);
            decision.AppointmentCancelled = true;
            decision.RequestCancelled = true;
            decision.DecisionRevision = Guid.NewGuid();
            decision.CancellationReason = "Private reason used only in the portal";
            await local.SaveChangesAsync(token);
        }
        await worker.SyncOnceAsync(token);
        await worker.SyncOnceAsync(token);

        var handler = new FakeOneSignal(_ => Accepted());
        using var client = new OneSignalBookingPushClient(new HttpClient(handler), options);
        var dispatcher = new BookingPushDispatcher(provider.GetRequiredService<IServiceScopeFactory>(),
            client, NullLogger<BookingPushDispatcher>.Instance);
        await dispatcher.DispatchOnceAsync(token);
        await dispatcher.DispatchOnceAsync(token);

        var body = Assert.Single(handler.Requests);
        Assert.Equal(customerId.ToString("N"), body.GetProperty("include_aliases").GetProperty("external_id")[0].GetString());
        Assert.Equal("Your grooming booking was cancelled.", body.GetProperty("contents").GetProperty("en").GetString());
        Assert.Equal("https://shop.example.test/Account", body.GetProperty("web_url").GetString());
        Assert.Equal("push", body.GetProperty("target_channel").GetString());
        Assert.True(body.GetProperty("isAnyWeb").GetBoolean());
        Assert.DoesNotContain("Private reason", body.GetRawText());
        Assert.DoesNotContain(bookingId.ToString(), body.GetRawText());

        await using var verify = provider.CreateAsyncScope();
        var db = verify.ServiceProvider.GetRequiredService<CloudDbContext>();
        Assert.True((await db.WebsiteGroomingRequests.SingleAsync(token)).RequestCancelled);
        var queue = await db.WebsiteBookingPushes.ToDictionaryAsync(message => message.Kind, token);
        Assert.Equal(2, queue.Count);
        Assert.Equal(WebsiteBookingPushOutcome.Suppressed, queue[WebsiteBookingPushKind.Confirmed].Outcome);
        Assert.Equal(WebsiteBookingPushOutcome.Accepted, queue[WebsiteBookingPushKind.Cancelled].Outcome);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Retry_reuses_the_key_and_checks_current_consent(bool revoke)
    {
        var token = TestContext.Current.CancellationToken;
        var options = Settings();
        await using var provider = ServiceProvider(options);
        await SeedAsync(provider, optedIn: true, token);
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        await new Worker(scopes, NullLogger<Worker>.Instance).SyncOnceAsync(token);
        var handler = new FakeOneSignal(count =>
        {
            if (count != 1) return new(HttpStatusCode.OK) { Content = new StringContent("{\"id\":\"\"}") };
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(10));
            return response;
        });
        using var client = new OneSignalBookingPushClient(new HttpClient(handler), options);
        var dispatcher = new BookingPushDispatcher(scopes, client, NullLogger<BookingPushDispatcher>.Instance);
        await dispatcher.DispatchOnceAsync(token);

        await using (var scope = provider.CreateAsyncScope())
        {
            var cloud = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
            var message = await cloud.WebsiteBookingPushes.SingleAsync(token);
            Assert.Null(message.Outcome);
            Assert.Equal(1, message.Attempts);
            Assert.True(message.NextAttemptUtc > DateTime.UtcNow.AddMinutes(9));
            message.NextAttemptUtc = DateTime.UtcNow.AddSeconds(-1);
            if (revoke) (await cloud.Customers.SingleAsync(token)).BookingPushEnabledAtUtc = null;
            await cloud.SaveChangesAsync(token);
        }

        await dispatcher.DispatchOnceAsync(token);
        Assert.Equal(revoke ? 1 : 2, handler.Requests.Count);
        if (!revoke)
            Assert.Equal(handler.Requests[0].GetProperty("idempotency_key").GetGuid(),
                handler.Requests[1].GetProperty("idempotency_key").GetGuid());

        await using var verify = provider.CreateAsyncScope();
        var db = verify.ServiceProvider.GetRequiredService<CloudDbContext>();
        Assert.Equal(revoke ? WebsiteBookingPushOutcome.Suppressed : WebsiteBookingPushOutcome.NoSubscription,
            (await db.WebsiteBookingPushes.SingleAsync(token)).Outcome);
    }

    [Fact]
    public async Task Customer_without_opt_in_gets_no_message()
    {
        var token = TestContext.Current.CancellationToken;
        await using var provider = ServiceProvider(Settings());
        await SeedAsync(provider, optedIn: false, token);
        await new Worker(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<Worker>.Instance).SyncOnceAsync(token);
        await using var scope = provider.CreateAsyncScope();
        var cloud = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        Assert.NotNull((await cloud.WebsiteGroomingRequests.SingleAsync(token)).AppointmentStartsAtUtc);
        Assert.Empty(await cloud.WebsiteBookingPushes.ToListAsync(token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Confirmation_is_accepted_or_expires_without_sending(bool expired)
    {
        var token = TestContext.Current.CancellationToken;
        var options = Settings();
        await using var provider = ServiceProvider(options);
        var (customerId, bookingId) = await SeedAsync(provider, optedIn: true, token);
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        await new Worker(scopes, NullLogger<Worker>.Instance).SyncOnceAsync(token);

        if (expired)
        {
            await using var advance = provider.CreateAsyncScope();
            var db = advance.ServiceProvider.GetRequiredService<CloudDbContext>();
            (await db.WebsiteBookingPushes.SingleAsync(token)).ExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync(token);
        }

        var handler = new FakeOneSignal(_ => Accepted());
        using var client = new OneSignalBookingPushClient(new HttpClient(handler), options);
        await new BookingPushDispatcher(scopes, client, NullLogger<BookingPushDispatcher>.Instance).DispatchOnceAsync(token);
        if (expired) Assert.Empty(handler.Requests);
        else
        {
            var body = Assert.Single(handler.Requests);
            Assert.Equal("Your grooming booking is confirmed.", body.GetProperty("contents").GetProperty("en").GetString());
            Assert.Equal(customerId.ToString("N"), body.GetProperty("include_aliases").GetProperty("external_id")[0].GetString());
            Assert.Equal("https://shop.example.test/Account", body.GetProperty("web_url").GetString());
            Assert.DoesNotContain(bookingId.ToString(), body.GetRawText());
            Assert.DoesNotContain("test@example.test", body.GetRawText());
        }

        await using var verify = provider.CreateAsyncScope();
        var cloud = verify.ServiceProvider.GetRequiredService<CloudDbContext>();
        Assert.Equal(expired ? WebsiteBookingPushOutcome.Expired : WebsiteBookingPushOutcome.Accepted,
            (await cloud.WebsiteBookingPushes.SingleAsync(token)).Outcome);
    }

    private static OneSignalOptions Settings() => new(new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["OneSignal:Enabled"] = "true",
            ["OneSignal:AppId"] = Guid.NewGuid().ToString(),
            ["OneSignal:ApiKey"] = "synthetic-test-key",
            ["OneSignal:PortalUrl"] = "https://shop.example.test/Account"
        }).Build());

    private static ServiceProvider ServiceProvider(OneSignalOptions pushOptions)
    {
        var databaseName = Guid.NewGuid().ToString("N");
        return new ServiceCollection().AddSingleton(pushOptions)
            .AddDbContext<CloudDbContext>(options => options.UseInMemoryDatabase($"cloud-{databaseName}"))
            .AddDbContext<LocalDbContext>(options => options.UseInMemoryDatabase($"local-{databaseName}"))
            .BuildServiceProvider();
    }

    private static async Task<(Guid CustomerId, Guid BookingId)> SeedAsync(IServiceProvider provider, bool optedIn,
        CancellationToken token)
    {
        await using var scope = provider.CreateAsyncScope();
        var cloud = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var local = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var now = DateTime.UtcNow;
        var customer = new Customer { FirstName = "Test", LastName = "User", Email = "test@example.test",
            BookingPushEnabledAtUtc = optedIn ? now.AddHours(-1) : null };
        var pet = new WebsitePet { CustomerId = customer.Id, Name = "Test dog", Species = "Dog" };
        var booking = new WebsiteGroomingRequest { CustomerId = customer.Id, PetId = pet.Id, DeliveredToShopAtUtc = now };
        cloud.AddRange(customer, pet, booking);
        local.WebsiteBookingInbox.Add(new WebsiteBookingInboxItem
        {
            Id = booking.Id, DecisionRevision = Guid.NewGuid(), AppointmentStartsAtUtc = now.AddHours(4)
        });
        await cloud.SaveChangesAsync(token);
        await local.SaveChangesAsync(token);
        return (customer.Id, booking.Id);
    }

    private static HttpResponseMessage Accepted() => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(new { id = Guid.NewGuid() }))
    };

    private sealed class FakeOneSignal(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        internal List<JsonElement> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal("https://api.onesignal.com/notifications?c=push", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Key synthetic-test-key", request.Headers.Authorization!.ToString());
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Requests.Add(json.RootElement.Clone());
            return respond(Requests.Count);
        }
    }
}
