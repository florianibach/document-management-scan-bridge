using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Threading.Channels;
using PaperlessScanBridge.Application.Notifications;

namespace PaperlessScanBridge.Infrastructure.Notifications;

public sealed class BackgroundNotificationDispatcher(
    IPushSubscriptionRepository subscriptions,
    IBackgroundNotificationDeliveryRepository deliveries,
    IPushNotificationSender sender,
    IOptions<BackgroundNotificationsOptions> options,
    IBackgroundNotificationKeyProvider keys,
    TimeProvider? timeProvider = null,
    ILogger<BackgroundNotificationDispatcher>? logger = null) : IBackgroundNotificationDispatcher
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly TimeProvider time = timeProvider ?? TimeProvider.System;
    private readonly ILogger<BackgroundNotificationDispatcher> log = logger ?? NullLogger<BackgroundNotificationDispatcher>.Instance;

    public async Task<int> DispatchAsync(BackgroundNotificationRequest request, CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled || !keys.Available) return 0;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!await deliveries.TryRecordAsync(request.ProfileId, request.SessionId, request.EventKey, time.GetUtcNow(), cancellationToken))
                return 0;
            var targets = await subscriptions.ListByProfileAsync(request.ProfileId, cancellationToken);
            if (targets.Count == 0) return 0;
            var message = new PushNotificationMessage(request.Title, request.Body, request.Tag, request.Url, request.EventKey);
            var delivered = 0;
            foreach (var target in targets)
            {
                PushDeliveryResult result;
                try { result = await sender.SendAsync(target, message, cancellationToken); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    log.LogWarning("Background notification delivery failed for session {SessionId} ({FailureType}).", request.SessionId, exception.GetType().Name);
                    result = PushDeliveryResult.Retry(exception.GetType().Name);
                }

                switch (result.Outcome)
                {
                    case PushDeliveryOutcome.Delivered:
                        await subscriptions.RecordDeliveryAsync(target.Id, true, result.StatusCode, time.GetUtcNow(), cancellationToken);
                        delivered++;
                        break;
                    case PushDeliveryOutcome.RemoveSubscription:
                        await subscriptions.DeleteByIdAsync(target.Id, cancellationToken);
                        log.LogInformation("Removed an invalid push subscription for session {SessionId} (status {StatusCode}).", request.SessionId, result.StatusCode);
                        break;
                    default:
                        await subscriptions.RecordDeliveryAsync(target.Id, false, result.StatusCode, time.GetUtcNow(), cancellationToken);
                        log.LogWarning("Background notification could not be delivered for session {SessionId} (failure {FailureType}, status {StatusCode}).",
                            request.SessionId, result.FailureType, result.StatusCode);
                        break;
                }
            }
            return delivered;
        }
        finally
        {
            gate.Release();
        }
    }
}

public sealed class BackgroundNotificationQueue(
    IBackgroundNotificationDispatcher dispatcher,
    ILogger<BackgroundNotificationQueue>? logger = null) : BackgroundService, IBackgroundNotificationTrigger
{
    private readonly Channel<BackgroundNotificationRequest> channel = Channel.CreateUnbounded<BackgroundNotificationRequest>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly ILogger<BackgroundNotificationQueue> log = logger ?? NullLogger<BackgroundNotificationQueue>.Instance;

    public void Notify(BackgroundNotificationRequest request) => channel.Writer.TryWrite(request);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var request in channel.Reader.ReadAllAsync(stoppingToken))
            {
                try { await dispatcher.DispatchAsync(request, stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception exception)
                {
                    log.LogWarning("Background notification processing failed for session {SessionId} ({FailureType}).", request.SessionId, exception.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
