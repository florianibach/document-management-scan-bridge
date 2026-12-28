using PaperlessScanBridge.Application.Notifications;
using PaperlessScanBridge.Application.Profiles;

namespace PaperlessScanBridge.Web;

public static class BackgroundNotificationEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/background-notifications/status", async (ICurrentProfileAccessor profiles, IBackgroundNotificationSubscriptionService service, CancellationToken cancellationToken) =>
        {
            var profile = await profiles.GetRequiredAsync(cancellationToken);
            return Results.Ok(await service.GetStatusAsync(profile.Id, cancellationToken));
        });

        app.MapPost("/api/background-notifications/subscriptions", async (PushSubscriptionRequest? request, ICurrentProfileAccessor profiles, IBackgroundNotificationSubscriptionService service, CancellationToken cancellationToken) =>
        {
            var profile = await profiles.GetRequiredAsync(cancellationToken);
            var result = await service.RegisterAsync(profile.Id, new(request?.Endpoint, request?.Keys?.P256dh, request?.Keys?.Auth, request?.DeviceLabel), cancellationToken);
            if (result.Unavailable) return Results.Json(new { error = result.Error }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (!result.Succeeded) return Results.BadRequest(new { error = result.Error });
            return Results.Ok(new { subscription = result.Subscription });
        });

        app.MapDelete("/api/background-notifications/subscriptions/{id}", async (string id, ICurrentProfileAccessor profiles, IBackgroundNotificationSubscriptionService service, CancellationToken cancellationToken) =>
        {
            var profile = await profiles.GetRequiredAsync(cancellationToken);
            return await service.RemoveAsync(profile.Id, id, cancellationToken) ? Results.NoContent() : Results.NotFound();
        });

        app.MapPost("/api/background-notifications/forget-device", async (ForgetDeviceRequest? request, ICurrentProfileAccessor profiles, IBackgroundNotificationSubscriptionService service, CancellationToken cancellationToken) =>
        {
            await profiles.GetRequiredAsync(cancellationToken);
            var removed = await service.ForgetDeviceAsync(request?.Endpoint ?? "", request?.ProfileToken ?? "", cancellationToken);
            return removed ? Results.NoContent() : Results.StatusCode(StatusCodes.Status403Forbidden);
        });
    }
}

public sealed record PushSubscriptionRequest(string? Endpoint, PushSubscriptionKeys? Keys, string? DeviceLabel);
public sealed record PushSubscriptionKeys(string? P256dh, string? Auth);
public sealed record ForgetDeviceRequest(string? Endpoint, string? ProfileToken);
