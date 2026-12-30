using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using PaperlessScanBridge.Application.Configuration;
using PaperlessScanBridge.Application.Documents;
using PaperlessScanBridge.Application.Paperless;
using PaperlessScanBridge.Application.Profiles;
using PaperlessScanBridge.Application.Scanning;
using PaperlessScanBridge.Infrastructure.Persistence;
using PaperlessScanBridge.Web;

namespace PaperlessScanBridge.IntegrationTests;

public sealed class ScanSessionRecoveryTests
{
    [Fact]
    public async Task DiscardIsProfileScopedBlocksActiveWorkAndSurvivesRestart()
    {
        using var fixture = new Fixture();
        using var server = fixture.NewServer();
        var id = await server.StartAsync(fixture.Owner, Fixture.Settings, false);
        Assert.False(await server.DiscardAsync(fixture.Other, id));
        Assert.False(await server.DiscardAsync(fixture.Owner, id));
        fixture.Scanner.Release.TrySetResult();
        await WaitUntilAsync(() => server.List(fixture.Owner).Single().Status.Contains("Scan abgeschlossen"));
        var open = server.Open(fixture.Owner, id)!;
        await open.EnsureReviewAsync();
        var revision = open.Revision;
        Assert.True(await server.DiscardAsync(fixture.Owner, id));
        Assert.Empty(server.List(fixture.Owner));
        Assert.Null(server.Open(fixture.Owner, id));
        Assert.False(await open.ExecuteAsync(revision, () => throw new Exception("Discarded scan executed")));
        using var restarted = fixture.NewServer();
        restarted.RecoverInterruptedJobs();
        Assert.Empty(restarted.List(fixture.Owner));
        Assert.Null(restarted.Open(fixture.Owner, id));
    }
    [Fact]
    public async Task ScanFinishesWithoutAnOpenBrowserAndRetainsEditsAcrossServerRestart()
    {
        using var fixture = new Fixture();
        using var server = fixture.NewServer();
        var id = await server.StartAsync(fixture.Owner, Fixture.Settings, false);
        Assert.Empty(server.List(fixture.Other));
        Assert.Null(server.Open(fixture.Other, id));
        Assert.Equal(id, Assert.Single(server.List(fixture.Owner)).Id);
        fixture.Scanner.Release.TrySetResult();
        await WaitUntilAsync(() => server.List(fixture.Owner).Single().Status.Contains("Scan abgeschlossen"));

        var firstBrowser = server.Open(fixture.Owner, id)!;
        Assert.Same(firstBrowser, server.Open(fixture.Owner with { DisplayName = "Second browser" }, id));
        await firstBrowser.EnsureReviewAsync();
        var pages = firstBrowser.Editor.Current!.Pages.ToArray();
        var version = firstBrowser.Revision;
        Assert.True(await firstBrowser.ExecuteAsync(version, async () =>
        {
            firstBrowser.Editor.Rotate(pages[0].Id);
            firstBrowser.Editor.Delete(pages[2].Id);
            await firstBrowser.Batch.LoadAsync(firstBrowser.Editor.Current!, fixture.Owner.Id);
            await firstBrowser.Batch.ToggleSplitAfterAsync(pages[0].Id);
            await firstBrowser.Batch.SetMetadataAsync(firstBrowser.Batch.Current!.Documents[0].Id, new("Saved title"));
        }));
        Assert.False(await firstBrowser.ExecuteAsync(version, () => throw new Exception("Stale edit executed")));

        using var restarted = fixture.NewServer();
        restarted.RecoverInterruptedJobs();
        var recovered = restarted.Open(fixture.Owner, id)!;
        await recovered.EnsureReviewAsync();
        Assert.Equal(90, recovered.Editor.Current!.Pages[0].RotationDegrees);
        Assert.Equal(2, recovered.Editor.Current.Pages.Count);
        Assert.Equal("Saved title", recovered.Batch.Current!.Documents[0].Metadata.Title);
        Assert.Equal(2, recovered.Batch.Current.Documents.Count);
        Assert.Equal(1, fixture.Scanner.Calls);
    }

    [Fact]
    public async Task RestartMarksInFlightUploadUnknownAndNeverSendsItAgain()
    {
        using var fixture = new Fixture();
        using var first = fixture.NewServer();
        var id = await first.StartAsync(fixture.Owner, Fixture.Settings, false);
        fixture.Scanner.Release.TrySetResult();
        await WaitUntilAsync(() => first.List(fixture.Owner).Single().Status.Contains("Scan abgeschlossen"));
        var session = first.Open(fixture.Owner, id)!;
        await session.EnsureReviewAsync();
        var document = session.Batch.Current!.Documents.Single().Id;
        var sending = session.ExecuteAsync(session.Revision, () => session.Batch.UploadAsync(document));
        await fixture.Upload.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(await session.ExecuteAsync(session.Revision, () => session.Batch.UploadAsync(document)));
        Assert.Equal("Uploading", first.List(fixture.Owner).Single().Status);

        try
        {
            using var restarted = fixture.NewServer();
            restarted.RecoverInterruptedJobs();
            var recovered = restarted.Open(fixture.Owner, id)!;
            Assert.Equal(BatchDocumentState.UploadOutcomeUnknown, recovered.Batch.Current!.Documents.Single().State);
            await recovered.Batch.UploadAsync(document);
            Assert.Equal(1, fixture.Upload.Calls);
        }
        finally { fixture.Upload.Release.TrySetResult(); await sending; }
        Assert.Empty(first.List(fixture.Owner));
    }

    [Fact]
    public async Task SkippedDocumentCompletesSessionWithoutCallingPaperlessAndRemainsDownloadable()
    {
        using var fixture = new Fixture();
        using var server = fixture.NewServer();
        var id = await server.StartAsync(fixture.Owner, Fixture.Settings, false);
        fixture.Scanner.Release.TrySetResult();
        await WaitUntilAsync(() => server.List(fixture.Owner).Single().Status.Contains("Scan abgeschlossen"));
        var session = server.Open(fixture.Owner, id)!;
        await session.EnsureReviewAsync();
        var document = session.Batch.Current!.Documents.Single().Id;
        Assert.True(await session.ExecuteAsync(session.Revision, async () =>
        {
            await session.Batch.CreatePdfAsync(document);
            await session.Batch.SkipAsync(document);
        }));
        Assert.Equal(BatchDocumentState.Skipped, session.Batch.Current!.Documents.Single().State);
        Assert.Equal(0, fixture.Upload.Calls);
        Assert.Empty(server.List(fixture.Owner));
        Assert.True(await server.ContainsDocumentAsync(id, document, CancellationToken.None));
        using var restarted = fixture.NewServer();
        restarted.RecoverInterruptedJobs();
        Assert.Null(restarted.Open(fixture.Owner, id));
    }

    [Fact]
    public async Task ElapsedWarningDoesNotRequireContinue()
    {
        using var fixture = new Fixture();
        using var server = fixture.NewServer();
        await server.StartAsync(fixture.Owner, Fixture.Settings, false);
        await WaitUntilAsync(() => server.List(fixture.Owner).Single().Status.Contains("no response is needed"));
        fixture.Scanner.Release.TrySetResult();
        await WaitUntilAsync(() => server.List(fixture.Owner).Single().Status.Contains("Scan abgeschlossen"));
    }

    [Fact]
    public async Task SavedDuplexWaitDoesNotStartBackPassUntilConfirmedAfterRestart()
    {
        using var fixture = new Fixture();
        Guid id;
        using (var first = fixture.NewServer())
        {
            id = await first.StartAsync(fixture.Owner, Fixture.Settings, true);
            fixture.Scanner.Release.TrySetResult();
            await WaitUntilAsync(() => first.List(fixture.Owner).Single().Status.Contains("Front sides complete"));
        }

        using var restarted = fixture.NewServer();
        restarted.RecoverInterruptedJobs();
        var session = restarted.Open(fixture.Owner, id)!;
        Assert.Equal(ManualDuplexState.AwaitingFlipConfirmation, session.Duplex.Current!.State);
        Assert.Equal(1, fixture.Scanner.Calls);
        Assert.True(await session.ExecuteAsync(session.Revision, () => session.Duplex.ConfirmFlipAsync(false)));
        await WaitUntilAsync(() => restarted.List(fixture.Owner).Single().Status.Contains("Duplex-Scan abgeschlossen"));
        await session.EnsureReviewAsync();
        Assert.Equal(6, session.Editor.Current!.Pages.Count);
        Assert.Equal(2, fixture.Scanner.Calls);
    }

    private static async Task WaitUntilAsync(Func<bool> done)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!done()) await Task.Delay(20, timeout.Token);
    }

    private sealed class Fixture : IDisposable
    {
        public static readonly SimplexScanSettings Settings = new("scanner", "ADF", ScanColorMode.Color, 300);
        private readonly string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        private readonly ServiceProvider services;
        public readonly UserProfile Owner = new("shared", "scan-bridge", "anonymous", "Shared", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        public readonly UserProfile Other = new("other", "oidc", "other", "Other", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        public readonly StubScanner Scanner = new();
        public readonly StubProcessor Upload = new();

        public Fixture()
        {
            Directory.CreateDirectory(root);
            services = new ServiceCollection()
                .AddDbContextFactory<BridgeDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(root, "bridge.db")};Pooling=False"))
                .AddSingleton(new TemporaryStorageOptions { Path = root })
                .AddSingleton(new ScannerOptions { ScanTimeoutSeconds = 1 })
                .AddSingleton<ISimplexScannerAdapter>(Scanner)
                .AddSingleton<IScanBatchProcessor>(Upload)
                .AddScoped<ScanJobProfile>()
                .AddScoped<ISimplexScanWorkflow, SimplexScanWorkflow>()
                .AddScoped<IManualDuplexWorkflow, ManualDuplexWorkflow>()
                .AddScoped<IPageEditingSession, PageEditingSession>()
                .BuildServiceProvider();
            using var db = services.GetRequiredService<IDbContextFactory<BridgeDbContext>>().CreateDbContext();
            db.Database.Migrate();
        }

        public ScanSessions NewServer() => new(services.GetRequiredService<IDbContextFactory<BridgeDbContext>>(),
            services.GetRequiredService<IServiceScopeFactory>(), new Lifetime(), NullLogger<ScanSessions>.Instance);

        public void Dispose() { services.Dispose(); Directory.Delete(root, true); }
    }

    private sealed class Lifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }

    private sealed class StubScanner : ISimplexScannerAdapter
    {
        public int Calls { get; private set; }
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ScanCaptureResult> CaptureAsync(string directory, SimplexScanSettings settings, CancellationToken token)
        {
            Calls++;
            await Release.Task.WaitAsync(token);
            var files = Enumerable.Range(1, 3).Select(i => Path.Combine(directory, $"page-{i:D4}.png")).ToArray();
            foreach (var file in files) await File.WriteAllBytesAsync(file, [137, 80, 78, 71, 13, 10, 26, 10], token);
            return new(files);
        }
    }

    private sealed class StubProcessor : IScanBatchProcessor
    {
        public int Calls { get; private set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task CreatePdfAsync(Guid sessionId, BatchDocument document, CancellationToken token) => Task.CompletedTask;
        public async Task<PaperlessResult> UploadAsync(Guid sessionId, BatchDocument document, CancellationToken token)
        {
            Calls++;
            Started.TrySetResult();
            await Release.Task.WaitAsync(token);
            return new(true, "accepted", TaskId: "task-test");
        }
    }
}
