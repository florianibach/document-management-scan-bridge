using Microsoft.EntityFrameworkCore;
using PaperlessScanBridge.Application.Notifications;

namespace PaperlessScanBridge.Infrastructure.Persistence;

public sealed class PushSubscriptionRepository(IDbContextFactory<BridgeDbContext> factory) : IPushSubscriptionRepository
{
    public async Task<IReadOnlyList<PushSubscriptionSecret>> ListByProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return (await db.PushSubscriptions.AsNoTracking().Where(row => row.ProfileId == profileId).ToListAsync(cancellationToken))
            .Select(ToSecret).ToArray();
    }

    public async Task<IReadOnlyList<PushSubscriptionInfo>> ListInfoByProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return (await db.PushSubscriptions.AsNoTracking().Where(row => row.ProfileId == profileId).ToListAsync(cancellationToken))
            .OrderBy(row => row.CreatedAt)
            .Select(row => new PushSubscriptionInfo(row.Id, row.Label, row.CreatedAt, row.FailureCount > 0))
            .ToArray();
    }

    public async Task<PushSubscriptionSecret?> FindByEndpointAsync(string endpoint, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var row = await db.PushSubscriptions.AsNoTracking().SingleOrDefaultAsync(item => item.Endpoint == endpoint, cancellationToken);
        return row is null ? null : ToSecret(row);
    }

    public async Task<int> CountByProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.PushSubscriptions.CountAsync(row => row.ProfileId == profileId, cancellationToken);
    }

    public async Task AddAsync(PushSubscriptionSecret subscription, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        db.PushSubscriptions.Add(ToEntity(subscription));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(PushSubscriptionSecret subscription, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var row = await db.PushSubscriptions.SingleAsync(item => item.Id == subscription.Id, cancellationToken);
        row.ProfileId = subscription.ProfileId;
        row.Endpoint = subscription.Endpoint;
        row.P256dh = subscription.P256dh;
        row.AuthSecret = subscription.AuthSecret;
        row.Label = subscription.Label;
        row.CreatedAt = subscription.CreatedAt;
        row.LastSuccessAt = subscription.LastSuccessAt;
        row.LastFailureAt = subscription.LastFailureAt;
        row.FailureCount = subscription.FailureCount;
        row.LastFailureStatusCode = subscription.LastFailureStatusCode;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteForProfileAsync(string profileId, string id, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.PushSubscriptions.Where(row => row.ProfileId == profileId && row.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
    }

    public async Task DeleteByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.PushSubscriptions.Where(row => row.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> DeleteByProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.PushSubscriptions.Where(row => row.ProfileId == profileId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> DeleteAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.PushSubscriptions.ExecuteDeleteAsync(cancellationToken);
    }

    public async Task RecordDeliveryAsync(string id, bool delivered, int? statusCode, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var row = await db.PushSubscriptions.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (row is null) return;
        if (delivered)
        {
            row.LastSuccessAt = now;
            row.FailureCount = 0;
            row.LastFailureStatusCode = null;
        }
        else
        {
            row.LastFailureAt = now;
            row.FailureCount++;
            row.LastFailureStatusCode = statusCode;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private static PushSubscriptionSecret ToSecret(PushSubscriptionEntity row) =>
        new(row.Id, row.ProfileId, row.Endpoint, row.P256dh, row.AuthSecret, row.Label, row.CreatedAt,
            row.LastSuccessAt, row.LastFailureAt, row.FailureCount, row.LastFailureStatusCode);

    private static PushSubscriptionEntity ToEntity(PushSubscriptionSecret value) => new()
    {
        Id = value.Id,
        ProfileId = value.ProfileId,
        Endpoint = value.Endpoint,
        P256dh = value.P256dh,
        AuthSecret = value.AuthSecret,
        Label = value.Label,
        CreatedAt = value.CreatedAt,
        LastSuccessAt = value.LastSuccessAt,
        LastFailureAt = value.LastFailureAt,
        FailureCount = value.FailureCount,
        LastFailureStatusCode = value.LastFailureStatusCode
    };
}
