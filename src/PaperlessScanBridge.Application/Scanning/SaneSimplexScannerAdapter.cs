using PaperlessScanBridge.Application.Configuration;

namespace PaperlessScanBridge.Application.Scanning;

public sealed class SaneSimplexScannerAdapter(IProcessRunner processRunner, ScannerOptions options, IScannerOperationGuard? operationGuard = null) : ISimplexScannerAdapter
{
    private readonly IScannerOperationGuard operationGuard = operationGuard ?? new ScannerOperationGuard();

    public async Task<ScanCaptureResult> CaptureAsync(string sessionDirectory, SimplexScanSettings settings, CancellationToken cancellationToken)
    {
        using var scanLease = operationGuard.BeginScan(settings.DeviceId);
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
