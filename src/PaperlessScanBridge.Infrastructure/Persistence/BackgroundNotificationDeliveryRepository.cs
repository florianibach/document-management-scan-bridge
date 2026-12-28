using Microsoft.EntityFrameworkCore;
using PaperlessScanBridge.Application.Notifications;

namespace PaperlessScanBridge.Infrastructure.Persistence;

public sealed class BackgroundNotificationDeliveryRepository(IDbContextFactory<BridgeDbContext> factory) : IBackgroundNotificationDeliveryRepository
{
    public async Task<bool> TryRecordAsync(string profileId, Guid sessionId, string eventKey, DateTimeOffset createdAt, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var entity = new BackgroundNotificationDeliveryEntity
        {
            ProfileId = profileId,
            SessionId = sessionId,
            EventKey = eventKey,
            CreatedAt = createdAt
        };
        db.BackgroundNotificationDeliveries.Add(entity);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            db.Entry(entity).State = EntityState.Detached;
            if (await db.BackgroundNotificationDeliveries.AsNoTracking().AnyAsync(row =>
                    row.ProfileId == profileId && row.SessionId == sessionId && row.EventKey == eventKey, cancellationToken))
                return false;
            throw;
        }
    }

    public async Task DeleteByProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.BackgroundNotificationDeliveries.Where(row => row.ProfileId == profileId).ExecuteDeleteAsync(cancellationToken);
    }
}
