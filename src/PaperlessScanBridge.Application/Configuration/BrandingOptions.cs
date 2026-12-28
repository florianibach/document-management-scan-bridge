namespace PaperlessScanBridge.Application.Configuration;

public sealed class BrandingOptions
{
    public const string SectionName = "Branding";
    public const string DefaultName = "Document Scan Bridge";
    public const string DefaultShortName = "Scan Bridge";

    public string? Name { get; init; }
    public string? ShortName { get; init; }

    public string ApplicationName => Clean(Name) ?? DefaultName;

    // If only the full name is configured, the launcher label follows it so one
    // environment variable is enough to distinguish a dev installation.
    public string ShortApplicationName => Clean(ShortName)
        ?? (Clean(Name) is not null ? ApplicationName : DefaultShortName);

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var cleaned = new string(value.Trim().Where(character => !char.IsControl(character)).ToArray());
        return cleaned.Length <= 80 ? cleaned : cleaned[..80];
    }
}
