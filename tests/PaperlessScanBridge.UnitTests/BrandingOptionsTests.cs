using PaperlessScanBridge.Application.Configuration;

namespace PaperlessScanBridge.UnitTests;

public sealed class BrandingOptionsTests
{
    [Fact]
    public void DefaultsKeepTheProductionPwaName()
    {
        var options = new BrandingOptions();
        Assert.Equal("Document Scan Bridge", options.ApplicationName);
        Assert.Equal("Scan Bridge", options.ShortApplicationName);
    }

    [Fact]
    public void OneNameVariableAlsoSetsTheLauncherShortName()
    {
        var options = new BrandingOptions { Name = " Scan Bridge Dev " };
        Assert.Equal("Scan Bridge Dev", options.ApplicationName);
        Assert.Equal("Scan Bridge Dev", options.ShortApplicationName);
    }

    [Fact]
    public void ShortNameCanBeConfiguredSeparatelyAndBlankValuesUseDefaults()
    {
        var custom = new BrandingOptions { Name = "Scan Bridge Dev", ShortName = "Scan Dev" };
        Assert.Equal("Scan Bridge Dev", custom.ApplicationName);
        Assert.Equal("Scan Dev", custom.ShortApplicationName);
        var blank = new BrandingOptions { Name = "   ", ShortName = "\t" };
        Assert.Equal("Document Scan Bridge", blank.ApplicationName);
        Assert.Equal("Scan Bridge", blank.ShortApplicationName);
    }

    [Fact]
    public void ControlCharactersAreRemovedAndNamesAreBounded()
    {
        var options = new BrandingOptions { Name = "Scan\tBridge\nDev" + new string('x', 100) };
        Assert.DoesNotContain('\t', options.ApplicationName);
        Assert.DoesNotContain('\n', options.ApplicationName);
        Assert.Equal(80, options.ApplicationName.Length);
    }
}
