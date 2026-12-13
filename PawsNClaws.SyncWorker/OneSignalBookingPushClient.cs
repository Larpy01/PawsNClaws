using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using PawsNClaws.Domain.Entities;

namespace PawsNClaws.SyncWorker;

internal sealed class OneSignalBookingPushClient(HttpClient http, OneSignalOptions options) : IDisposable
{
    internal async Task<PushSendResult> SendAsync(WebsiteBookingPush message, Guid customerId, DateTime now, CancellationToken token)
    {
        var ttl = (int)Math.Floor((message.ExpiresAtUtc - now).TotalSeconds);
        if (ttl <= 0) return new(WebsiteBookingPushOutcome.Expired);

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.onesignal.com/notifications?c=push");
        request.Headers.Authorization = new AuthenticationHeaderValue("Key", options.ApiKey);
        request.Content = JsonContent.Create(new
        {
            app_id = options.AppId,
            include_aliases = new { external_id = new[] { customerId.ToString("N") } },
            target_channel = "push",
            isAnyWeb = true,
            idempotency_key = message.Id,
            headings = new { en = "Paws N’ Claws" },
            contents = new
            {
                en = message.Kind == WebsiteBookingPushKind.Confirmed
                    ? "Your grooming booking is confirmed."
                    : "Your grooming booking was cancelled."
            },
            web_url = options.PortalUrl!.AbsoluteUri,
            ttl
        });

        try
        {
            using var response = await http.SendAsync(request, token);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout ||
                (int)response.StatusCode >= 500)
            {
                var retry = response.Headers.RetryAfter;
                return new(null, retry?.Delta ?? (retry?.Date - new DateTimeOffset(now, TimeSpan.Zero)));
            }
            if (!response.IsSuccessStatusCode) return new(WebsiteBookingPushOutcome.Failed);

            await using var stream = await response.Content.ReadAsStreamAsync(token);
            using var payload = await JsonDocument.ParseAsync(stream, cancellationToken: token);
            if (payload.RootElement.ValueKind != JsonValueKind.Object ||
                !payload.RootElement.TryGetProperty("id", out var id)) return new(null);
            if (id.ValueKind == JsonValueKind.Null || (id.ValueKind == JsonValueKind.String && id.GetString() == ""))
                return new(WebsiteBookingPushOutcome.NoSubscription);
            return id.ValueKind == JsonValueKind.String && id.TryGetGuid(out var providerId) && providerId != Guid.Empty
                ? new(WebsiteBookingPushOutcome.Accepted)
                : new(null);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException ||
            error is OperationCanceledException && !token.IsCancellationRequested)
        {
            return new(null);
        }
    }

    public void Dispose() => http.Dispose();
}

internal readonly record struct PushSendResult(WebsiteBookingPushOutcome? Outcome, TimeSpan? RetryAfter = null);
