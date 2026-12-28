using Bunit;
using Microsoft.JSInterop;
using PaperlessScanBridge.Web.Components;

namespace PaperlessScanBridge.ComponentTests;

public sealed class LocalTimeTests : BunitContext
{
    [Fact]
    public async Task FormatsInstantWithBrowserInterop()
    {
        var module = JSInterop.SetupModule("./browserTime.js");
        module.Setup<string>("format", _ => true).SetResult("12/27/26, 7:11 PM");

        var page = Render<LocalTime>(parameters => parameters.Add(value => value.Value, new DateTimeOffset(2026, 12, 27, 0, 11, 0, TimeSpan.Zero)));

        page.WaitForAssertion(() => Assert.Equal("12/27/26, 7:11 PM", page.Find("time").TextContent));
        Assert.Equal("2026-12-27T00:11:00.000Z", page.Find("time").GetAttribute("datetime"));
        Assert.Equal("datetime", page.Find("time").GetAttribute("data-local-time"));
    }

    [Fact]
    public void ShowsClearlyIdentifiedUtcFallbackWhenBrowserInteropIsUnavailable()
    {
        var module = JSInterop.SetupModule("./browserTime.js");
        module.Setup<string>("format", _ => true).SetException(new JSException("interop unavailable"));

        var page = Render<LocalTime>(parameters => parameters.Add(value => value.Value, new DateTimeOffset(2026, 12, 27, 0, 11, 0, TimeSpan.Zero)));

        Assert.Equal("2026-12-27 00:11 UTC", page.Find("time").TextContent);
        Assert.Equal("2026-12-27T00:11:00.000Z", page.Find("time").GetAttribute("datetime"));
        Assert.DoesNotContain("server", page.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UsesSameBrowserFormatterAfterReload()
    {
        var module = JSInterop.SetupModule("./browserTime.js");
        module.Setup<string>("format", _ => true).SetResult("27/12/2026, 01:11");
        var value = new DateTimeOffset(2026, 12, 27, 0, 11, 0, TimeSpan.Zero);

        var page = Render<LocalTime>(parameters => parameters.Add(item => item.Value, value));
        page.WaitForAssertion(() => Assert.Equal("27/12/2026, 01:11", page.Find("time").TextContent));

        page.Dispose();
        var reloaded = Render<LocalTime>(parameters => parameters.Add(item => item.Value, value));
        reloaded.WaitForAssertion(() => Assert.Equal("27/12/2026, 01:11", reloaded.Find("time").TextContent));
        Assert.Equal("2026-12-27T00:11:00.000Z", reloaded.Find("time").GetAttribute("datetime"));
    }

    [Fact]
    public void DateOnlyValuesKeepCalendarDateAttributesAndFormatting()
    {
        var module = JSInterop.SetupModule("./browserTime.js");
        module.Setup<string>("format", _ => true).SetException(new JSException("delayed"));

        var page = Render<LocalTime>(parameters => parameters
            .Add(value => value.Mode, "date")
            .Add(value => value.DateValue, "2027-01-01"));

        Assert.Equal("2027-01-01", page.Find("time").GetAttribute("datetime"));
        Assert.Equal("2027-01-01", page.Find("time").TextContent);
        Assert.Equal("date", page.Find("time").GetAttribute("data-local-time"));
        Assert.Equal(2, module.Invocations.First().Arguments.Count);
    }
}
