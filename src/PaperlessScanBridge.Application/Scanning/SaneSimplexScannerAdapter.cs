using PaperlessScanBridge.Application.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PaperlessScanBridge.Application.Scanning;

public sealed class SaneSimplexScannerAdapter(IProcessRunner processRunner, ScannerOptions options, IScannerOperationGuard? operationGuard = null,
    ISelectedScannerRepository? scanners = null, IScannerEndpointValidator? validator = null, ILogger<SaneSimplexScannerAdapter>? suppliedLogger = null) : ISimplexScannerAdapter
{
    private readonly IScannerOperationGuard operationGuard = operationGuard ?? new ScannerOperationGuard();
    private readonly ILogger<SaneSimplexScannerAdapter> logger = suppliedLogger ?? NullLogger<SaneSimplexScannerAdapter>.Instance;

    public async Task<ScanCaptureResult> CaptureAsync(string sessionDirectory, SimplexScanSettings settings, CancellationToken cancellationToken)
    {
        using var scanLease = operationGuard.BeginScan(settings.DeviceId);
        // The opt-in capability request is advisory, not a guarantee of waking the hardware.
        // Never retry acquisition and never use this response to choose another source.
        if (scanners is not null && validator is not null)
        {
            var matches = (await scanners.ListAsync(cancellationToken)).Where(s => s.SaneDeviceId == settings.DeviceId).ToArray();
            if (matches.Length == 1 && matches[0].ReadinessEnabled)
            {
                var scanner = matches[0];
                logger.LogInformation("Starting optional eSCL readiness probe before acquisition");
                try
                {
                    var probeResult = await validator.ValidateAsync(new("", scanner.DisplayName, scanner.IpAddress, scanner.Port, scanner.Protocol, scanner.EsclUrl), cancellationToken);
                    logger.LogInformation("Readiness probe finished: {Outcome}; continuing with source verification", probeResult.Succeeded ? "responded" : "unconfirmed");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    logger.LogWarning("Readiness probe failed ({FailureType}); continuing with source verification", exception.GetType().Name);
                }
            }
        }
        // A persisted SANE profile can outlive a restart or hardware/configuration change.
        // Never start a capture with a source that the addressed device no longer advertises.
        var inspection = await processRunner.RunAsync(new(options.Command,
            ["--help", "--device-name", settings.DeviceId], TimeSpan.FromSeconds(options.TimeoutSeconds)), cancellationToken);
        if (!inspection.Succeeded || !SaneOutputParser.ParseCapabilities(inspection.StandardOutput).Sources.Contains(settings.Source, StringComparer.Ordinal))
            throw new ScanSourceUnavailableException();

        var pattern = Path.Combine(sessionDirectory, "page-%04d.png");
        var arguments = new List<string>
        {
            "--device-name", settings.DeviceId,
            "--source", settings.Source,
            "--mode", settings.ColorMode switch { ScanColorMode.Color => "Color", ScanColorMode.Grayscale => "Gray", _ => "Lineart" },
            "--resolution", settings.ResolutionDpi.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--format", "png",
            "--batch=" + pattern
        };
        if (!IsFeeder(settings.Source)) arguments.AddRange(["--batch-count", "1"]);

        var result = await processRunner.RunAsync(new(options.Command, arguments, TimeSpan.FromSeconds(options.MaximumScanDurationSeconds)), cancellationToken);
        if (!result.Succeeded) throw new InvalidOperationException($"scanimage exited with code {result.ExitCode}.");
        return new(Directory.GetFiles(sessionDirectory, "page-*.png").Order(StringComparer.Ordinal).ToArray());
    }

    private static bool IsFeeder(string source) => source.Contains("ADF", StringComparison.OrdinalIgnoreCase)
        || source.Contains("Feeder", StringComparison.OrdinalIgnoreCase);
}

public sealed class ScanSourceUnavailableException()
    : InvalidOperationException("The selected scan source could not be verified. Refresh scanner capabilities and select an available source.");
