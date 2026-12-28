using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PaperlessScanBridge.Application.Notifications;

namespace PaperlessScanBridge.Infrastructure.Notifications;

public sealed class WebPushNotificationSender(
    IHttpClientFactory clients,
    IOptions<BackgroundNotificationsOptions> options,
    IBackgroundNotificationKeyProvider keys,
    TimeProvider? timeProvider = null,
    ILogger<WebPushNotificationSender>? logger = null) : IPushNotificationSender
{
    public const string HttpClientName = "web-push";
    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
    private readonly ILogger<WebPushNotificationSender> log = logger ?? NullLogger<WebPushNotificationSender>.Instance;

    public static bool ShouldRemoveSubscription(int status) => status is 400 or 404 or 410;

    public async Task<PushDeliveryResult> SendAsync(PushSubscriptionSecret subscription, PushNotificationMessage message, CancellationToken cancellationToken = default)
    {
        if (!keys.Available || string.IsNullOrWhiteSpace(keys.PublicKey) || string.IsNullOrWhiteSpace(keys.PrivateKey))
            return PushDeliveryResult.Retry("Unavailable");

        byte[] body;
        string authorization;
        try
        {
            var payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                title = message.Title,
                body = message.Body,
                tag = message.Tag,
                url = message.Url,
                eventKey = message.EventKey
            });
            body = WebPushProtocol.Encrypt(System.Text.Encoding.UTF8.GetString(payload), subscription.P256dh, subscription.AuthSecret);
            authorization = WebPushProtocol.CreateVapidAuthorization(subscription.Endpoint, keys.PublicKey, keys.PrivateKey,
                options.Value.VapidSubject, time.GetUtcNow());
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or System.Security.Cryptography.CryptographicException)
        {
            log.LogWarning("Push payload could not be prepared ({FailureType}).", exception.GetType().Name);
            return PushDeliveryResult.Retry(exception.GetType().Name);
        }

        using var client = clients.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, subscription.Endpoint);
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        request.Headers.TryAddWithoutValidation("TTL", "600");
        request.Headers.TryAddWithoutValidation("Urgency", "high");
        request.Content = new ByteArrayContent(body);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content.Headers.TryAddWithoutValidation("Content-Encoding", "aes128gcm");

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var status = (int)response.StatusCode;
            if (status is >= 200 and < 300) return PushDeliveryResult.Delivered(status);
            if (ShouldRemoveSubscription(status)) return PushDeliveryResult.Remove(status);
            return PushDeliveryResult.Retry("HttpStatus", status);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PushDeliveryResult.Retry("Timeout");
        }
        catch (HttpRequestException exception)
        {
            return PushDeliveryResult.Retry(exception.GetType().Name);
        }
    }
}
