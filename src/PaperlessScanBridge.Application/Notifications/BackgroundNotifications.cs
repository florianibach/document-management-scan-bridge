using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using PaperlessScanBridge.Application.Scanning;

namespace PaperlessScanBridge.Application.Notifications;

public sealed class BackgroundNotificationsOptions
{
    public const string SectionName = "BackgroundNotifications";
    public bool Enabled { get; init; }
    public string? VapidPublicKey { get; init; }
    public string? VapidPrivateKey { get; init; }
    [Required] public string VapidSubject { get; init; } = "mailto:scan-bridge@localhost";
    [Required] public string VapidKeyFile { get; init; } = "data/background-notifications-vapid.json";
    [Range(1, 50)] public int MaxSubscriptionsPerProfile { get; init; } = 10;
    [Range(1, 60)] public int RequestTimeoutSeconds { get; init; } = 10;
}

public sealed record PushSubscriptionInfo(string Id, string Label, DateTimeOffset CreatedAt, bool LastDeliveryFailed);

public sealed record PushSubscriptionSecret(
    string Id,
    string ProfileId,
    string Endpoint,
    string P256dh,
    string AuthSecret,
    string Label,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSuccessAt,
    DateTimeOffset? LastFailureAt,
    int FailureCount,
    int? LastFailureStatusCode);

public sealed record PushSubscriptionRegistration(string? Endpoint, string? P256dh, string? AuthSecret, string? DeviceLabel);

public sealed record PushSubscriptionMutationResult(bool Succeeded, string? Error, PushSubscriptionInfo? Subscription, bool Unavailable = false);

public sealed record BackgroundNotificationStatus(bool Enabled, bool Available, string? PublicKey, string ProfileToken, IReadOnlyList<PushSubscriptionInfo> Subscriptions);

public sealed record PushNotificationMessage(string Title, string Body, string Tag, string Url, string EventKey);

public enum PushDeliveryOutcome { Delivered, RemoveSubscription, RetryableFailure }

public sealed record PushDeliveryResult(PushDeliveryOutcome Outcome, int? StatusCode = null, string? FailureType = null)
{
    public static PushDeliveryResult Delivered(int statusCode) => new(PushDeliveryOutcome.Delivered, statusCode);
    public static PushDeliveryResult Remove(int statusCode) => new(PushDeliveryOutcome.RemoveSubscription, statusCode);
    public static PushDeliveryResult Retry(string? failureType = null, int? statusCode = null) => new(PushDeliveryOutcome.RetryableFailure, statusCode, failureType);
}

public sealed record BackgroundNotificationRequest(string ProfileId, Guid SessionId, string EventKey, string Title, string Body)
{
    public string Tag => $"scan-{SessionId:N}";
    public string Url => $"/scan/{SessionId:D}";
}

public interface IBackgroundNotificationKeyProvider
{
    bool Available { get; }
    string? PublicKey { get; }
    string? PrivateKey { get; }
}

public interface IPushSubscriptionRepository
{
    Task<IReadOnlyList<PushSubscriptionSecret>> ListByProfileAsync(string profileId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PushSubscriptionInfo>> ListInfoByProfileAsync(string profileId, CancellationToken cancellationToken = default);
    Task<PushSubscriptionSecret?> FindByEndpointAsync(string endpoint, CancellationToken cancellationToken = default);
    Task<int> CountByProfileAsync(string profileId, CancellationToken cancellationToken = default);
    Task AddAsync(PushSubscriptionSecret subscription, CancellationToken cancellationToken = default);
    Task UpdateAsync(PushSubscriptionSecret subscription, CancellationToken cancellationToken = default);
    Task<bool> DeleteForProfileAsync(string profileId, string id, CancellationToken cancellationToken = default);
    Task DeleteByIdAsync(string id, CancellationToken cancellationToken = default);
    Task<int> DeleteByProfileAsync(string profileId, CancellationToken cancellationToken = default);
    Task<int> DeleteAllAsync(CancellationToken cancellationToken = default);
    Task RecordDeliveryAsync(string id, bool delivered, int? statusCode, DateTimeOffset now, CancellationToken cancellationToken = default);
}

public interface IBackgroundNotificationDeliveryRepository
{
    Task<bool> TryRecordAsync(string profileId, Guid sessionId, string eventKey, DateTimeOffset createdAt, CancellationToken cancellationToken = default);
    Task DeleteByProfileAsync(string profileId, CancellationToken cancellationToken = default);
}

public interface IPushNotificationSender
{
    Task<PushDeliveryResult> SendAsync(PushSubscriptionSecret subscription, PushNotificationMessage message, CancellationToken cancellationToken = default);
}

public interface IBackgroundNotificationDispatcher
{
    Task<int> DispatchAsync(BackgroundNotificationRequest request, CancellationToken cancellationToken = default);
}

public interface IBackgroundNotificationTrigger
{
    void Notify(BackgroundNotificationRequest request);
}

public interface IBackgroundNotificationSubscriptionService
{
    Task<BackgroundNotificationStatus> GetStatusAsync(string profileId, CancellationToken cancellationToken = default);
    Task<PushSubscriptionMutationResult> RegisterAsync(string profileId, PushSubscriptionRegistration registration, CancellationToken cancellationToken = default);
    Task<bool> RemoveAsync(string profileId, string id, CancellationToken cancellationToken = default);
    Task<bool> ForgetDeviceAsync(string endpoint, string profileToken, CancellationToken cancellationToken = default);
    Task RemoveAllForProfileAsync(string profileId, CancellationToken cancellationToken = default);
    Task RemoveAllAsync(CancellationToken cancellationToken = default);
}

public static class BackgroundNotificationEvents
{
    public static IReadOnlyList<BackgroundNotificationRequest> FromSnapshots(string profileId, Guid sessionId, ScanJobSnapshot? scan, ManualDuplexSnapshot? duplex)
    {
        var requests = new List<BackgroundNotificationRequest>(2);
        if (scan is not null)
        {
            var key = $"{sessionId:N}:{scan.State}{(scan.State == ScanJobState.AwaitingUserDecision ? ":" + scan.TimeoutDecisionNumber : "")}";
            var (title, body) = scan.State switch
            {
                ScanJobState.AwaitingUserDecision => ("Scan needs a decision", "The scan is still running. Return to Scan Bridge to keep waiting or cancel the scan."),
                ScanJobState.Completed => ("Scan completed", "The scan finished. Open Scan Bridge to review the pages."),
                ScanJobState.Failed => ("Scan failed", "The scan failed. Open Scan Bridge to check the scanner."),
                ScanJobState.Cancelled => ("Scan cancelled", "The scan was cancelled. No further action is needed."),
                _ => (null, null)
            };
            if (title is not null && body is not null)
                requests.Add(new(profileId, sessionId, key, title, body));
        }
        if (duplex is not null)
        {
            var key = $"{sessionId:N}:{duplex.State}";
            var (title, body) = duplex.State switch
            {
                ManualDuplexState.AwaitingFlipConfirmation => ("Flip the stack", "The front sides are ready. Open Scan Bridge to flip the stack and start the back sides."),
                ManualDuplexState.PageCountMismatch => ("Duplex scan needs a decision", "The two passes have different page counts. Open Scan Bridge to check the stack."),
                ManualDuplexState.Completed => ("Duplex scan completed", "The duplex scan finished. Open Scan Bridge to review the pages."),
                ManualDuplexState.Failed => ("Duplex scan failed", "The duplex scan failed. Open Scan Bridge to check the scanner and stack."),
                ManualDuplexState.Cancelled => ("Duplex scan cancelled", "The duplex scan was cancelled. No further action is needed."),
                _ => (null, null)
            };
            if (title is not null && body is not null)
                requests.Add(new(profileId, sessionId, key, title, body));
        }
        return requests;
    }
}

public sealed class BackgroundNotificationSubscriptionService(
    IPushSubscriptionRepository repository,
    IBackgroundNotificationKeyProvider keys,
    BackgroundNotificationsOptions options,
    TimeProvider? timeProvider = null) : IBackgroundNotificationSubscriptionService
{
    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;

    public static string ProfileToken(string profileId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("PaperlessScanBridge.ProfileToken.v1:" + profileId));
        return Convert.ToHexString(hash.AsSpan(0, 16)).ToLowerInvariant();
    }

    public async Task<BackgroundNotificationStatus> GetStatusAsync(string profileId, CancellationToken cancellationToken = default)
    {
        var available = options.Enabled && keys.Available && !string.IsNullOrWhiteSpace(keys.PublicKey);
        var subscriptions = available ? await repository.ListInfoByProfileAsync(profileId, cancellationToken) : [];
        return new(options.Enabled, available, available ? keys.PublicKey : null, ProfileToken(profileId), subscriptions);
    }

    public async Task<PushSubscriptionMutationResult> RegisterAsync(string profileId, PushSubscriptionRegistration registration, CancellationToken cancellationToken = default)
    {
        if (!options.Enabled || !keys.Available)
            return new(false, "Background notifications are not enabled on this server.", null, true);

        if (!TryValidateEndpoint(registration.Endpoint, out var endpoint))
            return new(false, "The push subscription endpoint must be an absolute HTTPS URL.", null);
        if (!TryValidateKey(registration.P256dh, expectedLength: 65, out var p256dh) || p256dh[0] != 0x04)
            return new(false, "The push subscription public key is invalid.", null);
        if (!TryValidateKey(registration.AuthSecret, expectedLength: 16, out var auth))
            return new(false, "The push subscription auth secret is invalid.", null);

        var label = NormalizeLabel(registration.DeviceLabel);
        var now = time.GetUtcNow();
        var existing = await repository.FindByEndpointAsync(endpoint, cancellationToken);
        if (existing is null)
        {
            if (await repository.CountByProfileAsync(profileId, cancellationToken) >= options.MaxSubscriptionsPerProfile)
                return new(false, "Too many subscribed devices for this profile. Remove an old device first.", null);
            var added = new PushSubscriptionSecret(Guid.NewGuid().ToString("N"), profileId, endpoint, registration.P256dh!, registration.AuthSecret!, label, now, null, null, 0, null);
            await repository.AddAsync(added, cancellationToken);
            return new(true, null, ToInfo(added), false);
        }

        if (existing.ProfileId != profileId && await repository.CountByProfileAsync(profileId, cancellationToken) >= options.MaxSubscriptionsPerProfile)
            return new(false, "Too many subscribed devices for this profile. Remove an old device first.", null);
        var reassigned = existing.ProfileId != profileId;
        var updated = existing with
        {
            ProfileId = profileId,
            P256dh = registration.P256dh!,
            AuthSecret = registration.AuthSecret!,
            Label = label,
            CreatedAt = reassigned ? now : existing.CreatedAt,
            LastSuccessAt = null,
            LastFailureAt = null,
            FailureCount = 0,
            LastFailureStatusCode = null
        };
        await repository.UpdateAsync(updated, cancellationToken);
        return new(true, null, ToInfo(updated), false);
    }

    public Task<bool> RemoveAsync(string profileId, string id, CancellationToken cancellationToken = default) =>
        repository.DeleteForProfileAsync(profileId, id, cancellationToken);

    public async Task<bool> ForgetDeviceAsync(string endpoint, string profileToken, CancellationToken cancellationToken = default)
    {
        if (!TryValidateEndpoint(endpoint, out var normalized)) return true;
        if (string.IsNullOrWhiteSpace(profileToken) || profileToken.Length > 128) return false;
        var row = await repository.FindByEndpointAsync(normalized, cancellationToken);
        if (row is null) return true;
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(ProfileToken(row.ProfileId)), Encoding.UTF8.GetBytes(profileToken))) return false;
        await repository.DeleteByIdAsync(row.Id, cancellationToken);
        return true;
    }

    public Task RemoveAllForProfileAsync(string profileId, CancellationToken cancellationToken = default) => repository.DeleteByProfileAsync(profileId, cancellationToken);
    public Task RemoveAllAsync(CancellationToken cancellationToken = default) => repository.DeleteAllAsync(cancellationToken);

    private static PushSubscriptionInfo ToInfo(PushSubscriptionSecret subscription) => new(subscription.Id, subscription.Label, subscription.CreatedAt, subscription.FailureCount > 0);

    private static string NormalizeLabel(string? value)
    {
        var label = string.IsNullOrWhiteSpace(value) ? "Unknown device" : value.Trim();
        label = new string(label.Where(character => !char.IsControl(character)).ToArray());
        return label.Length <= 80 ? label : label[..80];
    }

    private static bool TryValidateEndpoint(string? value, out string endpoint)
    {
        endpoint = "";
        if (string.IsNullOrWhiteSpace(value) || value.Length > 2048) return false;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo)) return false;
        endpoint = uri.AbsoluteUri;
        return true;
    }

    private static bool TryValidateKey(string? value, int expectedLength, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(value) || value.Length > 256) return false;
        try { bytes = WebPushProtocol.Base64UrlDecode(value); }
        catch (FormatException) { return false; }
        return bytes.Length == expectedLength;
    }
}
