using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PaperlessScanBridge.Application.Configuration;
using PaperlessScanBridge.Application.Documents;
using PaperlessScanBridge.Application.Profiles;
using PaperlessScanBridge.Application.Notifications;
using PaperlessScanBridge.Application.Scanning;
using PaperlessScanBridge.Infrastructure.Persistence;

namespace PaperlessScanBridge.Web;

public sealed record SavedScan(SimplexScanSettings Settings, bool IsDuplex, ScanJobSnapshot? Scan = null,
    ManualDuplexSnapshot? Duplex = null, PageEditingSnapshot? Pages = null, ScanBatchSnapshot? Batch = null, bool Discarded = false)
{
    public bool Finished => Discarded || Batch is { Documents.Count: > 0 } batch && batch.CompletedCount == batch.Documents.Count;
    public string Status => Batch?.Documents.Any(d => d.State == BatchDocumentState.UploadOutcomeUnknown) == true
        ? "Upload outcome unknown"
        : Batch?.Documents.Any(d => d.State == BatchDocumentState.Uploading) == true ? "Uploading"
        : Pages is not null ? $"Review · {Pages.Pages.Count} page(s)"
        : Duplex?.Message ?? Scan?.Message ?? "Scan not started";
}

public sealed record OpenScan(Guid Id, DateTimeOffset CreatedAt, string Status);

// One application instance owns the physical scanner and the live jobs. SQLite is the durable
// source for recovery, not a distributed work queue. No job is dispatched again after a restart.
public sealed class ScanSessions(IDbContextFactory<BridgeDbContext> database, IServiceScopeFactory scopes,
    IHostApplicationLifetime lifetime, ILogger<ScanSessions> logger, IScanBatchStore? legacyBatches = null,
    IBackgroundNotificationTrigger? notificationTrigger = null) : IDisposable
{
    private readonly object sync = new();
    private readonly Dictionary<Guid, ScanSession> live = [];

    public IReadOnlyList<OpenScan> List(UserProfile profile)
    {
        using var db = database.CreateDbContext();
        return db.ScanSessionOwners.AsNoTracking().Where(r => r.ProfileId == profile.Id && r.SnapshotJson != null)
            .AsEnumerable().OrderByDescending(r => r.CreatedAt).Select(r => (r, Read(r)))
            .Where(item => !item.Item2.Finished).Select(item => new OpenScan(item.r.SessionId, item.r.CreatedAt, item.Item2.Status)).ToArray();
    }

    public ScanSession? Open(UserProfile profile, Guid id)
    {
        lock (sync)
        {
            if (live.TryGetValue(id, out var existing)) return existing.Owner == profile.Id && !existing.Finished ? existing : null;
            using var db = database.CreateDbContext();
            var row = db.ScanSessionOwners.AsNoTracking().SingleOrDefault(r => r.ProfileId == profile.Id && r.SessionId == id && r.SnapshotJson != null);
            if (row is null) return null;
            var saved = Read(row);
            if (saved.Finished) return null;
            return Attach(profile, id, saved, restoring: true);
        }
    }

    public Task<Guid> StartAsync(UserProfile profile, SimplexScanSettings settings, bool duplex)
    {
        var id = Guid.NewGuid();
        var saved = new SavedScan(settings, duplex);
        lock (sync)
        {
            if (live.Values.Any(s => s.IsCapturingOn(settings.DeviceId)))
                throw new InvalidOperationException("This scanner already has an open capture. Return to that scan first.");
            using var db = database.CreateDbContext();
            if (db.ScanSessionOwners.AsNoTracking().Where(r => r.SnapshotJson != null).AsEnumerable().Select(Read).Any(s =>
                !s.Discarded && s.Settings.DeviceId == settings.DeviceId && s.Duplex?.State is ManualDuplexState.AwaitingFlipConfirmation or ManualDuplexState.PageCountMismatch))
                throw new InvalidOperationException("This scanner has a duplex scan waiting for the stack to be flipped.");
            db.ScanSessionOwners.Add(new() { SessionId = id, ProfileId = profile.Id,
                CreatedAt = DateTimeOffset.UtcNow, SnapshotJson = JsonSerializer.Serialize(saved) });
            db.SaveChanges();
            var session = Attach(profile, id, saved, restoring: false);
            // Both workflow Start methods publish their active state synchronously before dispatching.
            session.StartAsync(lifetime.ApplicationStopping).GetAwaiter().GetResult();
        }
        return Task.FromResult(id);
    }

    public async Task<bool> DiscardAsync(UserProfile profile, Guid id)
    {
        var session = Open(profile, id);
        return session is not null && await session.DiscardAsync();
    }

    public void RecoverInterruptedJobs()
    {
        using var db = database.CreateDbContext();
        foreach (var row in db.ScanSessionOwners.Where(r => r.SnapshotJson != null).ToList())
        {
            var saved = Read(row);
            var recovered = ScanSession.Recover(saved);
            if (recovered != saved) row.SnapshotJson = JsonSerializer.Serialize(recovered);
        }
        db.SaveChanges();
    }

    public async Task<bool> ContainsDocumentAsync(Guid sessionId, Guid documentId, CancellationToken token)
    {
        await using var db = await database.CreateDbContextAsync(token);
        var row = await db.ScanSessionOwners.AsNoTracking().SingleOrDefaultAsync(r => r.SessionId == sessionId, token);
        if (row is null) return false;
        var batch = row.SnapshotJson is not null ? Read(row).Batch : legacyBatches is null
            ? null : await legacyBatches.LoadAsync(sessionId, row.ProfileId, token);
        return batch?.Documents.Any(d => d.Id == documentId &&
            d.State is BatchDocumentState.Ready or BatchDocumentState.Uploaded or BatchDocumentState.Skipped or BatchDocumentState.Uploading or BatchDocumentState.UploadOutcomeUnknown or BatchDocumentState.Failed) == true;
    }

    private ScanSession Attach(UserProfile profile, Guid id, SavedScan saved, bool restoring)
    {
        var scope = scopes.CreateScope();
        try
        {
            scope.ServiceProvider.GetRequiredService<ScanJobProfile>().Owner = profile;
            var session = new ScanSession(id, profile.Id, saved, scope, value => Persist(id, profile.Id, value), logger, notificationTrigger);
            if (restoring) session.Restore(lifetime.ApplicationStopping);
            live.Add(id, session);
            return session;
        }
        catch { scope.Dispose(); throw; }
    }

    private void Persist(Guid id, string owner, SavedScan saved)
    {
        using var db = database.CreateDbContext();
        var row = db.ScanSessionOwners.Single(r => r.SessionId == id && r.ProfileId == owner);
        row.SnapshotJson = JsonSerializer.Serialize(saved);
        db.SaveChanges();
    }

    private static SavedScan Read(ScanSessionOwnerEntity row) => JsonSerializer.Deserialize<SavedScan>(row.SnapshotJson!)!;

    public void Dispose()
    {
        lock (sync) foreach (var session in live.Values) session.Dispose();
    }
}

public sealed class ScanSession : IScanBatchStore, IDisposable
{
    private readonly IServiceScope scope;
    private readonly Action<SavedScan> persist;
    private readonly ILogger logger;
    private readonly IBackgroundNotificationTrigger? notificationTrigger;
    private readonly object journal = new();
    private readonly SemaphoreSlim commands = new(1, 1);
    private volatile SavedScan saved;
    private long revision;
    public Guid Id { get; }
    internal string Owner { get; }
    public long Revision => Interlocked.Read(ref revision);
    internal bool Finished => saved.Finished;
    public SimplexScanWorkflow Simplex { get; }
    public ManualDuplexWorkflow Duplex { get; }
    public PageEditingSession Editor { get; }
    public ScanBatchWorkflow Batch { get; }
    public event Action? Changed;

    internal ScanSession(Guid id, string owner, SavedScan saved, IServiceScope scope, Action<SavedScan> persist, ILogger logger, IBackgroundNotificationTrigger? notificationTrigger = null)
    {
        Id = id;
        Owner = owner;
        this.saved = saved;
        this.scope = scope;
        this.persist = persist;
        this.logger = logger;
        this.notificationTrigger = notificationTrigger;
        var services = scope.ServiceProvider;
        Simplex = (SimplexScanWorkflow)services.GetRequiredService<ISimplexScanWorkflow>();
        Duplex = (ManualDuplexWorkflow)services.GetRequiredService<IManualDuplexWorkflow>();
        Editor = (PageEditingSession)services.GetRequiredService<IPageEditingSession>();
        Batch = new(this, services.GetRequiredService<IScanBatchProcessor>());
        Simplex.Changed += CaptureChanged;
        Duplex.Changed += CaptureChanged;
        Batch.Changed += Notify;
    }

    internal bool IsCapturingOn(string deviceId) => saved.Settings.DeviceId == deviceId &&
        (Simplex.Current?.IsActive == true || Duplex.Current?.IsActive == true);

    internal Task StartAsync(CancellationToken stoppingToken) => saved.IsDuplex
        ? Duplex.StartAsync(Id, saved.Settings, stoppingToken)
        : Simplex.StartAsync(Id, saved.Settings, nonBlockingWarning: true, stoppingToken);

    internal static SavedScan Recover(SavedScan saved)
    {
        var scan = saved.Scan;
        var duplex = saved.Duplex;
        const string interrupted = "The server stopped during capture. Check the paper stack before starting a new scan.";
        if (scan?.IsActive == true) scan = scan with { State = ScanJobState.Failed, Message = interrupted };
        if (duplex?.State is ManualDuplexState.ScanningFronts or ManualDuplexState.ScanningBacks)
            duplex = duplex with { State = ManualDuplexState.Failed, Message = interrupted };
        var batch = saved.Batch;
        if (batch?.Documents.Any(d => d.State is BatchDocumentState.Uploading or BatchDocumentState.CreatingPdf) == true)
            batch = ScanBatchWorkflow.RecoverAfterRestart(batch);
        return saved with { Scan = scan, Duplex = duplex, Batch = batch };
    }

    internal void Restore(CancellationToken stoppingToken)
    {
        var recovered = Recover(saved);
        Simplex.Restore(recovered.Scan);
        Duplex.Restore(recovered.Duplex, recovered.Settings, stoppingToken);
        if (recovered.Pages is { } pages) Editor.Restore(pages);
        Batch.Restore(recovered.Batch, Owner);
        recovered = recovered with { Duplex = Duplex.Current };
        if (recovered != saved) Save(recovered);
    }

    public async Task EnsureReviewAsync()
    {
        await commands.WaitAsync();
        try
        {
            if (saved.Discarded || Editor.Current is not null ||
                (saved.Scan?.State != ScanJobState.Completed && saved.Duplex?.State != ManualDuplexState.Completed)) return;
            await Editor.LoadAsync(Id, saved.IsDuplex);
            await Batch.LoadAsync(Editor.Current!, Owner);
        }
        finally { commands.Release(); }
    }

    public async Task<bool> ExecuteAsync(long expectedRevision, Func<Task> command)
    {
        if (!await commands.WaitAsync(0)) return false;
        try
        {
            if (saved.Discarded || Revision != expectedRevision) return false;
            await command();
            return true;
        }
        finally { commands.Release(); }
    }

    internal async Task<bool> DiscardAsync()
    {
        if (!await commands.WaitAsync(0)) return false;
        try
        {
            lock (journal)
            {
                if (saved.Discarded || Simplex.Current?.IsActive == true || Duplex.Current?.IsActive == true ||
                    saved.Batch?.Documents.Any(d => d.State is BatchDocumentState.Uploading or BatchDocumentState.CreatingPdf) == true)
                    return false;
                Save(saved with { Discarded = true });
            }
            Notify();
            return true;
        }
        finally { commands.Release(); }
    }

    private void CaptureChanged()
    {
        try
        {
            lock (journal) Save(saved with { Scan = Simplex.Current, Duplex = Duplex.Current });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not save capture state for scan {SessionId}", Id);
        }
        NotifyCaptureState();
        Notify();
    }

    private void NotifyCaptureState()
    {
        if (notificationTrigger is null) return;
        foreach (var request in BackgroundNotificationEvents.FromSnapshots(Owner, Id, saved.Scan, saved.Duplex))
        {
            try { notificationTrigger.Notify(request); }
            catch (Exception exception)
            {
                logger.LogWarning("Could not queue background notification for scan {SessionId} ({FailureType})", Id, exception.GetType().Name);
            }
        }
    }

    private void Save(SavedScan value)
    {
        persist(value);
        saved = value;
        Interlocked.Increment(ref revision);
    }

    private void Notify() => Changed?.Invoke();

    Task<ScanBatchSnapshot?> IScanBatchStore.LoadAsync(Guid sessionId, string profileId, CancellationToken token)
        => Task.FromResult(saved.Batch);

    Task IScanBatchStore.SaveAsync(ScanBatchSnapshot batch, string profileId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (journal) Save(saved with { Batch = batch, Pages = Editor.Current });
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        Simplex.Changed -= CaptureChanged;
        Duplex.Changed -= CaptureChanged;
        Batch.Changed -= Notify;
        scope.Dispose();
    }
}
