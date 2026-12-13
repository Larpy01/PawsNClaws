using PawsNClaws.Domain.Entities;
using PawsNClaws.Infastructure.Persistence.Cloud;

namespace PawsNClaws.SyncWorker;

internal static class BookingPushOutbox
{
    internal static void ApplyDecision(CloudDbContext db, WebsiteGroomingRequest request,
        WebsiteBookingInboxItem decision, Guid revision, DateTime now, bool optedIn)
    {
        var wasCancelled = request.RequestCancelled || request.AppointmentCancelled;
        var isCancelled = decision.RequestCancelled || decision.AppointmentCancelled;
        var oldStart = request.AppointmentStartsAtUtc;
        var newStart = decision.AppointmentStartsAtUtc;
        var statusChanged = wasCancelled != isCancelled || (!isCancelled && oldStart != newStart);
        request.AppointmentStartsAtUtc = newStart;
        request.AppointmentCancelled = decision.AppointmentCancelled;
        request.RequestCancelled = decision.RequestCancelled;
        request.CancellationReason = decision.CancellationReason;
        if (!statusChanged) return;

        request.BookingPushRevision = revision;
        if (!optedIn || (!isCancelled && (newStart is null || newStart <= now))) return;

        var expires = now.AddDays(1);
        if (!isCancelled && newStart!.Value < expires) expires = newStart.Value;
        db.WebsiteBookingPushes.Add(new WebsiteBookingPush
        {
            BookingId = request.Id, DecisionRevision = revision,
            Kind = isCancelled ? WebsiteBookingPushKind.Cancelled : WebsiteBookingPushKind.Confirmed,
            CreatedAtUtc = now, NextAttemptUtc = now, ExpiresAtUtc = expires
        });
    }

    internal static bool CanSend(WebsiteBookingPush message, WebsiteGroomingRequest request, Customer customer) =>
        request.BookingPushRevision == message.DecisionRevision &&
        customer.DataDeletionRequestedAtUtc is null &&
        customer.BookingPushEnabledAtUtc is { } optedIn && optedIn <= message.CreatedAtUtc;
}
