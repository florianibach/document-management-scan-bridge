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
    private sealed class WritingRunner(string sources = "Flatbed|ADF Simplex") : IProcessRunner
    {
        public ProcessRequest? Request { get; private set; }
        public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
        {
            if (request.Arguments[0] == "--help")
                return Task.FromResult(new ProcessResult(0, $"--source {sources} [Flatbed]", ""));
            Request = request;
            var pattern = request.Arguments.Single(value => value.StartsWith("--batch=", StringComparison.Ordinal))[8..];
            File.WriteAllText(pattern.Replace("%04d", "0002"), "two");
            File.WriteAllText(pattern.Replace("%04d", "0001"), "one");
            return Task.FromResult(new ProcessResult(0, "", ""));
        }
    }
}
