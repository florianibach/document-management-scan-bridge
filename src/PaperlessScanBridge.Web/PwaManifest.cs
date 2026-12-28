using System.Text.Json;
using System.Text.Json.Nodes;
using PaperlessScanBridge.Application.Configuration;

namespace PaperlessScanBridge.Web;

public static class PwaManifest
{
    public const string DefaultTemplate = """
        {
          "id": "/",
          "name": "Document Scan Bridge",
          "short_name": "Scan Bridge",
          "description": "Scan documents and send them to Paperless-ngx.",
          "start_url": "/",
          "scope": "/",
          "display": "standalone",
          "background_color": "#F8FAFC",
          "theme_color": "#0F172A",
          "icons": [
            { "src": "/icons/scan-bridge-192.png", "sizes": "192x192", "type": "image/png", "purpose": "any" },
            { "src": "/icons/scan-bridge-512.png", "sizes": "512x512", "type": "image/png", "purpose": "any" },
            { "src": "/icons/scan-bridge-maskable-512.png", "sizes": "512x512", "type": "image/png", "purpose": "maskable" }
          ]
        }
        """;

    public static string LoadTemplate(string? webRootPath)
    {
        var path = Path.Combine(webRootPath ?? "", "manifest.webmanifest");
        return !string.IsNullOrWhiteSpace(webRootPath) && File.Exists(path) ? File.ReadAllText(path) : DefaultTemplate;
    }

    public static string Create(string templateJson, BrandingOptions branding)
    {
        var document = JsonNode.Parse(templateJson)?.AsObject()
            ?? throw new InvalidOperationException("The PWA manifest template must be a JSON object.");
        document["name"] = branding.ApplicationName;
        document["short_name"] = branding.ShortApplicationName;
        return document.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }
}
