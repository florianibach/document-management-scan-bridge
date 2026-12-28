using System.Text.Json;
using PaperlessScanBridge.Application.Configuration;
using PaperlessScanBridge.Web;

namespace PaperlessScanBridge.IntegrationTests;

public sealed class PwaManifestTests
{
    [Fact]
    public void DefaultManifestKeepsProductionNamesAndIcons()
    {
        var manifest = JsonDocument.Parse(PwaManifest.Create(PwaManifest.DefaultTemplate, new BrandingOptions())).RootElement;
        Assert.Equal("Document Scan Bridge", manifest.GetProperty("name").GetString());
        Assert.Equal("Scan Bridge", manifest.GetProperty("short_name").GetString());
        Assert.Equal("/", manifest.GetProperty("start_url").GetString());
        Assert.Equal("standalone", manifest.GetProperty("display").GetString());
        Assert.Equal(3, manifest.GetProperty("icons").GetArrayLength());
    }

    [Fact]
    public void ConfiguredNameChangesManifestAndSingleVariableChangesLauncherName()
    {
        var manifest = JsonDocument.Parse(PwaManifest.Create(PwaManifest.DefaultTemplate, new BrandingOptions { Name = "Scan Bridge Dev" })).RootElement;
        Assert.Equal("Scan Bridge Dev", manifest.GetProperty("name").GetString());
        Assert.Equal("Scan Bridge Dev", manifest.GetProperty("short_name").GetString());

        var separate = JsonDocument.Parse(PwaManifest.Create(PwaManifest.DefaultTemplate, new BrandingOptions { Name = "Scan Bridge Dev", ShortName = "Scan Dev" })).RootElement;
        Assert.Equal("Scan Bridge Dev", separate.GetProperty("name").GetString());
        Assert.Equal("Scan Dev", separate.GetProperty("short_name").GetString());
    }

    [Fact]
    public void RepositoryTemplateIsReadableAndMissingTemplateFallsBack()
    {
        var directory = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(directory, "PaperlessScanBridge.slnx")))
        {
            var parent = Directory.GetParent(directory) ?? throw new InvalidOperationException("Repository root not found.");
            directory = parent.FullName;
        }
        var template = PwaManifest.LoadTemplate(Path.Combine(directory, "src/PaperlessScanBridge.Web/wwwroot"));
        Assert.Contains("\"short_name\": \"Scan Bridge\"", template);
        Assert.Contains("\"short_name\": \"Scan Bridge\"", PwaManifest.LoadTemplate(Path.Combine(directory, "does-not-exist")));
    }
}
