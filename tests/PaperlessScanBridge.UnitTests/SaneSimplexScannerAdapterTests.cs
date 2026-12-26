using PaperlessScanBridge.Application.Configuration;
using PaperlessScanBridge.Application.Scanning;

namespace PaperlessScanBridge.UnitTests;

public sealed class SaneSimplexScannerAdapterTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "sane-adapter-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task BuildsSafeAdfArgumentsAndReturnsOrderedPages()
    {
        Directory.CreateDirectory(directory);
        var runner = new WritingRunner();
        var adapter = new SaneSimplexScannerAdapter(runner, new ScannerOptions { DeviceId = "airscan:e0:HP", TimeoutSeconds = 17, ScanTimeoutSeconds = 60, MaximumScanDurationSeconds = 900 });
        var result = await adapter.CaptureAsync(directory, new("airscan:e0:HP", "ADF Simplex", ScanColorMode.Grayscale, 300), default);
        Assert.Equal(2, result.PageFiles.Count);
        Assert.Equal("--device-name", runner.Request!.Arguments[0]);
        Assert.Contains("airscan:e0:HP", runner.Request.Arguments);
        Assert.Equal(new[] { "--source", "ADF Simplex" }, runner.Request.Arguments.Skip(2).Take(2));
        Assert.Contains("--batch=" + Path.Combine(directory, "page-%04d.png"), runner.Request.Arguments);
        Assert.DoesNotContain("--batch-count", runner.Request.Arguments);
        Assert.Equal(TimeSpan.FromMinutes(15), runner.Request.Timeout);
    }

    [Fact]
    public async Task LimitsFlatbedToOnePageAndMapsLineart()
    {
        Directory.CreateDirectory(directory);
        var runner = new WritingRunner();
        await new SaneSimplexScannerAdapter(runner, new()).CaptureAsync(directory, new("device", "Flatbed", ScanColorMode.BlackAndWhite, 100), default);
        Assert.Contains("--batch-count", runner.Request!.Arguments);
        Assert.Contains("Lineart", runner.Request.Arguments);
    }

    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    [Fact]
    public async Task StaleFeederIsRejectedBeforeAnyCaptureCommand()
    {
        var runner = new WritingRunner("Flatbed");
        var adapter = new SaneSimplexScannerAdapter(runner, new());
        await Assert.ThrowsAsync<ScanSourceUnavailableException>(() => adapter.CaptureAsync(directory, new("device", "Old ADF", ScanColorMode.Color, 300), default));
        Assert.Null(runner.Request);
    }

    [Theory]
    [InlineData(false, true, 0)]
    [InlineData(true, true, 1)]
    [InlineData(true, false, 1)]
    public async Task ReadinessIsOptionalAndNeverChangesSourceOrRepeatsCapture(bool enabled, bool responds, int expectedProbes)
    {
        Directory.CreateDirectory(directory);
        var runner = new WritingRunner();
        var probe = new Probe(responds);
        var scanner = new SelectedScanner(1, "Scanner", "127.0.0.1", 80, "http", "http://127.0.0.1/eSCL", DateTimeOffset.UtcNow, "device", ReadinessEnabled: enabled);
        var adapter = new SaneSimplexScannerAdapter(runner, new(), scanners: new Repository(scanner), validator: probe);
        await adapter.CaptureAsync(directory, new("device", "ADF Simplex", ScanColorMode.Color, 300), default);
        Assert.Equal(expectedProbes, probe.Calls);
        Assert.Equal(1, runner.Captures);
        Assert.Equal("ADF Simplex", runner.Request!.Arguments[3]);
    }

    [Fact]
    public async Task CancellationDuringReadinessDoesNotAcquirePages()
    {
        var runner = new WritingRunner();
        var scanner = new SelectedScanner(1, "Scanner", "127.0.0.1", 80, "http", "http://127.0.0.1/eSCL", DateTimeOffset.UtcNow, "device", ReadinessEnabled: true);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var adapter = new SaneSimplexScannerAdapter(runner, new(), scanners: new Repository(scanner), validator: new Probe(true));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => adapter.CaptureAsync(directory, new("device", "ADF Simplex", ScanColorMode.Color, 300), cancellation.Token));
        Assert.Equal(0, runner.Captures);
    }

    private sealed class Probe(bool responds) : IScannerEndpointValidator
    {
        public int Calls { get; private set; }
        public Task<ScannerEndpointValidationResult> ValidateAsync(DiscoveredScanner scanner, CancellationToken token)
        { Calls++; token.ThrowIfCancellationRequested(); return Task.FromResult(new ScannerEndpointValidationResult(responds)); }
    }
    private sealed class Repository(SelectedScanner scanner) : ISelectedScannerRepository
    {
        public Task<IReadOnlyList<SelectedScanner>> ListAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<SelectedScanner>>([scanner]);
        public Task<SelectedScanner?> GetAsync(CancellationToken token) => throw new NotImplementedException();
        public Task<SelectedScanner?> GetByIdAsync(long id, CancellationToken token) => throw new NotImplementedException();
        public Task<SelectedScanner> SaveAsync(DiscoveredScanner value, DateTimeOffset time, CancellationToken token) => throw new NotImplementedException();
        public Task<SelectedScanner> SaveSaneProfileAsync(long id, ScannerDevice device, ScannerCapabilities capabilities, CancellationToken token) => throw new NotImplementedException();
    }
    private sealed class WritingRunner(string sources = "Flatbed|ADF Simplex") : IProcessRunner
    {
        public ProcessRequest? Request { get; private set; }
        public int Captures { get; private set; }
        public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
        {
            if (request.Arguments[0] == "--help")
                return Task.FromResult(new ProcessResult(0, $"--source {sources} [Flatbed]", ""));
            Request = request;
            Captures++;
            var pattern = request.Arguments.Single(value => value.StartsWith("--batch=", StringComparison.Ordinal))[8..];
            File.WriteAllText(pattern.Replace("%04d", "0002"), "two");
            File.WriteAllText(pattern.Replace("%04d", "0001"), "one");
            return Task.FromResult(new ProcessResult(0, "", ""));
        }
    }
}
