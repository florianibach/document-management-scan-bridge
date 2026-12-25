using PaperlessScanBridge.Application.Scanning;
using PaperlessScanBridge.Infrastructure.Processes;

namespace PaperlessScanBridge.IntegrationTests;

public sealed class ScannerSetupOperationGateTests
{
    [Fact]
    public async Task CancellingRealBackendWorkDoesNotReleaseGateUntilThatWorkUnwinds()
    {
        if (OperatingSystem.IsWindows()) return;
        var gate = new ScannerSetupOperationGate(TimeSpan.FromSeconds(15));
        using var request = new CancellationTokenSource();
        using (var operation = gate.TryBegin(request.Token)!)
        {
            var pending = new SystemProcessRunner().RunAsync(new("/bin/sh", ["-c", "exec sleep 30"], TimeSpan.FromSeconds(40)), operation.Token);
            Assert.Null(gate.TryBegin());
            await request.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
            Assert.Null(gate.TryBegin());
        }
        using var retry = gate.TryBegin();
        Assert.NotNull(retry);
        Assert.False(retry.Token.IsCancellationRequested);
    }
}
