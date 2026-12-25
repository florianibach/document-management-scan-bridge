namespace PaperlessScanBridge.Web;

internal static class ScannerSetupEndpoints
{
    internal static IResult Busy() => Results.Conflict(new { Diagnostic = "Another scanner setup action is still running. Try again when it finishes." });
}
