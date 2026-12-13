using Microsoft.EntityFrameworkCore;
using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Cloud;

namespace PawsNClaws.SyncWorker;

internal sealed class BookingPushDispatcher(IServiceScopeFactory scopes, OneSignalBookingPushClient client,
    ILogger<BookingPushDispatcher> log) : BackgroundService
{
    private const int MaxAttempts = 8;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await DispatchOnceAsync(stoppingToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another worker finished this row. OneSignal deduplicates attempts by row ID.
            }
            catch (Exception error) when (error is Microsoft.Data.SqlClient.SqlException or DbUpdateException)
            {
                log.LogWarning("Booking notification database is unavailable ({ErrorType}).", error.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task DispatchOnceAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
        var now = DateTime.UtcNow;
        var messages = await db.WebsiteBookingPushes
            .Where(message => message.FinishedAtUtc == null &&
                (message.NextAttemptUtc <= now || message.ExpiresAtUtc <= now))
            .OrderBy(message => message.NextAttemptUtc).ThenBy(message => message.Id)
            .Take(25).ToListAsync(token);

        foreach (var message in messages)
        {
            now = DateTime.UtcNow;
            if (message.ExpiresAtUtc <= now)
            {
                Finish(message, WebsiteBookingPushOutcome.Expired, now);
            }
            else
            {
                var recipient = await (from booking in db.WebsiteGroomingRequests.AsNoTracking()
                                       join customer in db.Customers.AsNoTracking() on booking.CustomerId equals customer.Id
                                       where booking.Id == message.BookingId
                                       select new { booking, customer }).SingleOrDefaultAsync(token);
                if (recipient is null || !BookingPushOutbox.CanSend(message, recipient.booking, recipient.customer))
                {
                    Finish(message, WebsiteBookingPushOutcome.Suppressed, now);
                }
                else
                {
                    var result = await client.SendAsync(message, recipient.customer.Id, now, token);
                    message.Attempts++;
                    if (result.Outcome.HasValue || message.Attempts >= MaxAttempts)
                    {
                        var finalOutcome = result.Outcome ?? WebsiteBookingPushOutcome.Failed;
                        Finish(message, finalOutcome, now);
                        if (finalOutcome == WebsiteBookingPushOutcome.Failed)
                            log.LogWarning("OneSignal rejected a booking notification or exhausted its retries.");
                    }
                    else
                    {
                        var backoff = TimeSpan.FromMinutes(Math.Min(60, 1 << message.Attempts));
                        if (result.RetryAfter > backoff) backoff = result.RetryAfter.Value;
                        message.NextAttemptUtc = backoff >= message.ExpiresAtUtc - now ? message.ExpiresAtUtc : now + backoff;
                    }
                }
            }
            await db.SaveChangesAsync(token);
        }

        var cutoff = now.AddDays(-30);
        var old = await db.WebsiteBookingPushes.Where(message => message.FinishedAtUtc < cutoff)
            .OrderBy(message => message.FinishedAtUtc).Take(100).ToListAsync(token);
        if (old.Count == 0) return;
        db.WebsiteBookingPushes.RemoveRange(old);
        await db.SaveChangesAsync(token);
    }

    private static void Finish(WebsiteBookingPush message, WebsiteBookingPushOutcome outcome, DateTime now)
    {
        message.Outcome = outcome;
        message.FinishedAtUtc = now;
    }
}
