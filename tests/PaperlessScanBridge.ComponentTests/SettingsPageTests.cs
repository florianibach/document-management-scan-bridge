using Bunit;
using Microsoft.Extensions.DependencyInjection;
using PaperlessScanBridge.Application.Paperless;
using PaperlessScanBridge.Application.Configuration;
using PaperlessScanBridge.Application.Profiles;
using PaperlessScanBridge.Application.Scanning;
using PaperlessScanBridge.Web.Components.Pages;

namespace PaperlessScanBridge.ComponentTests;

public sealed class SettingsPageTests : BunitContext
{
    private readonly BunitJSModuleInterop notifications;
    private readonly BunitJSModuleInterop backgroundNotifications;
    private readonly BunitJSModuleInterop browserTime;
    public SettingsPageTests()
    {
        Services.AddSingleton(new BrandingOptions());
        Services.AddSingleton(new PaperlessOptions());
        Services.AddSingleton(new ScannerSetupOperationGate(TimeSpan.FromMinutes(1)));
        notifications = JSInterop.SetupModule("./scanNotifications.js");
        notifications.Setup<string>("getState").SetResult("disabled");
        notifications.Setup<string>("enable").SetResult("enabled");
        notifications.Setup<string>("disable").SetResult("disabled");
        backgroundNotifications = JSInterop.SetupModule("./backgroundNotifications.js");
        backgroundNotifications.Setup<string>("getState", _ => true).SetResult(BackgroundStateJson());
        backgroundNotifications.Setup<string>("enable", _ => true).SetResult(BackgroundResultJson(BackgroundStateJson()));
        backgroundNotifications.Setup<string>("disable", _ => true).SetResult(BackgroundResultJson(BackgroundStateJson()));
        backgroundNotifications.Setup<string>("removeSubscription", _ => true).SetResult(BackgroundResultJson(BackgroundStateJson()));
        browserTime = JSInterop.SetupModule("./browserTime.js");
        browserTime.Setup<string>("format", _ => true).SetResult("Dec 27, 2026, 1:11 AM");
    }

    private static string BackgroundStateJson(bool supported = false, string? supportReason = "unsupported", string permission = "unsupported",
        bool serverReachable = true, bool enabledOnServer = false, bool available = false, string? profileToken = "profile-token",
        string subscriptions = "[]", bool subscribed = false, string? currentSubscriptionId = null) =>
        $$"""{"supported":{{(supported ? "true" : "false")}},"supportReason":{{Json(supportReason)}},"permission":"{{permission}}","serverReachable":{{(serverReachable ? "true" : "false")}},"serverError":null,"enabledOnServer":{{(enabledOnServer ? "true" : "false")}},"available":{{(available ? "true" : "false")}},"profileToken":{{Json(profileToken)}},"subscriptions":{{subscriptions}},"subscribed":{{(subscribed ? "true" : "false")}},"currentSubscriptionId":{{Json(currentSubscriptionId)}},"error":null}""";

    private static string BackgroundResultJson(string stateJson, string? error = null) =>
        $$"""{"state":{{stateJson}},"error":{{Json(error)}}}""";

    private static string Json(string? value) => value is null ? "null" : System.Text.Json.JsonSerializer.Serialize(value);
    [Fact]
    public void AnonymousPaperlessEnvironmentValuesAreReadOnlyAndTokenIsNotExposed()
    {
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(new DiscoveryStub());
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new AnonymousConfigurationStub());
        Services.AddSingleton<IPaperlessClient>(new PaperlessStub());

        var page = Render<Settings>();

        var url = page.Find("#paperless-url-value");
        Assert.Equal("DD", url.TagName);
        Assert.Contains("bg-body-secondary", url.ClassList);
        Assert.Equal("https://paperless.environment.test", url.TextContent.Trim());
        Assert.Equal("DD", page.Find("#paperless-token-status").TagName);
        Assert.Contains("••••••••••••", page.Find("#paperless-token-status").TextContent);
        Assert.Contains("PAPERLESS_URL", page.Markup);
        Assert.Contains("PAPERLESS_TOKEN", page.Markup);
        Assert.DoesNotContain("environment-secret", page.Markup);
        Assert.DoesNotContain(page.FindAll("input"), input => input.Id == "replace-token");
        Assert.DoesNotContain(page.FindAll("button"), button => button.TextContent.Contains("Validate and activate connection"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HttpWarningIsShownForReadOnlyAndEditablePaperlessConfiguration(bool readOnly)
    {
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(new DiscoveryStub());
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new HttpConfigurationStub(readOnly));
        Services.AddSingleton<IPaperlessClient>(new PaperlessStub());

        var page = Render<Settings>();

        var warning = page.Find("#paperless-http-warning");
        Assert.Equal("alert", warning.GetAttribute("role"));
        Assert.Contains("Unencrypted Paperless connection", warning.TextContent);
        Assert.Contains("API token, metadata, or documents", warning.TextContent);
        Assert.Contains("Use HTTPS whenever possible", warning.TextContent);
    }

    [Fact]
    public void HttpsConfigurationDoesNotShowHttpWarning()
    {
        AddAnonymousServices();
        var page = Render<Settings>();
        Assert.Empty(page.FindAll("#paperless-http-warning"));
    }

    [Fact]
    public void DeploymentCanSuppressHttpWarningWithoutChangingHttpConfiguration()
    {
        Services.AddSingleton(new PaperlessOptions { ShowHttpWarning=false });
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(new DiscoveryStub());
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new HttpConfigurationStub(true));
        Services.AddSingleton<IPaperlessClient>(new PaperlessStub());

        var page = Render<Settings>();

        Assert.Empty(page.FindAll("#paperless-http-warning"));
        Assert.Equal("http://paperless.lan:8000", page.Find("#paperless-url-value").TextContent.Trim());
    }

    [Fact]
    public async Task NotificationPermissionIsManagedOnlyFromSettingsAfterExplicitAction()
    {
        AddAnonymousServices();
        var page = Render<Settings>();
        Assert.DoesNotContain(notifications.Invocations, invocation => invocation.Identifier == "enable");
        await page.FindAll("button").Single(button => button.TextContent.Contains("Enable notifications")).ClickAsync(new());
        Assert.Single(notifications.Invocations, invocation => invocation.Identifier == "enable");
        Assert.Contains("Disable notifications", page.Markup);
        Assert.Contains("open tab is in the background", page.Markup);
    }

    [Theory]
    [InlineData("denied", "Notifications are blocked by the browser")]
    [InlineData("unsupported", "This browser does not support notifications")]
    public void UnavailableNotificationsKeepAnActionableVisibleState(string state, string diagnostic)
    {
        notifications.Setup<string>("getState").SetResult(state);
        AddAnonymousServices();

        var page = Render<Settings>();

        page.WaitForAssertion(() => Assert.Contains(diagnostic, page.Markup));
        Assert.True(page.FindAll("button").Single(button => button.TextContent.Contains("Enable notifications")).HasAttribute("disabled"));
        Assert.DoesNotContain(notifications.Invocations, invocation => invocation.Identifier == "enable");
    }

    [Fact]
    public async Task AuthenticatedOwnerCanRevealStoredTokenWithSessionWarning()
    {
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(new DiscoveryStub());
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new AuthenticatedConfigurationStub());
        Services.AddSingleton<IPaperlessClient>(new PaperlessStub());
        var page = Render<Settings>();
        var token = page.Find("#paperless-token");
        Assert.Equal("password", token.GetAttribute("type"));
        Assert.DoesNotContain("stored-secret-never-rendered", page.Markup);
        await page.Find("#toggle-paperless-token").ClickAsync(new());
        Assert.Equal("text", page.Find("#paperless-token").GetAttribute("type"));
        Assert.Equal("owner-secret", page.Find("#paperless-token").GetAttribute("value"));
        Assert.Contains("active signed-in browser session", page.Markup);
        Assert.Empty(page.FindAll("#replace-token"));
        Assert.Empty(page.FindAll("#deployment-token"));
    }

    [Fact]
    public async Task SavedScannerRequiresConfirmationAndReportsActiveScanConflict()
    {
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(new SavedScannerDiscoveryStub());
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new AnonymousConfigurationStub());
        Services.AddSingleton<IPaperlessClient>(new PaperlessStub());
        var page = Render<Settings>();

        await page.FindAll("button").Single(button => button.TextContent.Contains("Forget scanner")).ClickAsync(new());
        Assert.Contains("repairs every profile default", page.Markup);
        Assert.Contains("unrelated system configuration are not changed", page.Markup);
        await page.FindAll("button").Single(button => button.TextContent.Contains("Confirm forget")).ClickAsync(new());
        Assert.Contains("A scan is active", page.Markup);
        Assert.Contains("Finish or cancel it", page.Markup);
    }

    [Fact]
    public async Task ForgetLocksBothScannerGroupsAndRestoresThemAfterTimeoutAndRetry()
    {
        var operation = new TaskCompletionSource<ForgetScannerResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var discovery = new SavedScannerDiscoveryStub { Pending = operation.Task };
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(discovery);
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new AnonymousConfigurationStub());
        Services.AddSingleton<IPaperlessClient>(new PaperlessStub());
        var page = Render<Settings>();
        await page.FindAll("button").Single(button => button.TextContent.Contains("Forget scanner")).ClickAsync(new());
        var pending = page.FindAll("button").Single(button => button.TextContent.Contains("Confirm forget")).ClickAsync(new());
        page.WaitForAssertion(() =>
        {
            Assert.Equal(2, page.FindAll("fieldset[aria-busy=true][disabled]").Count);
            Assert.Contains("Forgetting the saved scanner", page.FindAll("[role=status]").Single(status => status.TextContent.Contains("Forgetting")).TextContent);
            Assert.False(page.Find("#load-paperless-choices").HasAttribute("disabled"));
        });
        operation.SetException(new TimeoutException());
        await pending;
        Assert.Contains("timed out", page.Find("#forget-scanner-status").TextContent);
        Assert.Empty(page.FindAll("fieldset[disabled]"));
        discovery.Pending = Task.FromResult(new ForgetScannerResult(true, null, "The scanner was forgotten."));
        await page.FindAll("button").Single(button => button.TextContent.Contains("Confirm forget")).ClickAsync(new());
        Assert.Contains("was forgotten", page.Find("#forget-scanner-status").TextContent);
        Assert.DoesNotContain("Forget scanner", page.Markup);
    }

    [Fact]
    public async Task NewlyAddedScannerImmediatelyPopulatesScanDefaults()
    {
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(new AddScannerDiscoveryStub());
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new AnonymousConfigurationStub());
        Services.AddSingleton<IPaperlessClient>(new PaperlessStub());
        var page = Render<Settings>();

        await page.FindAll("button").Single(button => button.TextContent.Contains("Search for scanners")).ClickAsync(new());
        await page.FindAll("button").Single(button => button.TextContent.Contains("Select and validate")).ClickAsync(new());

        Assert.Equal("7", page.Find("#default-scanner").GetAttribute("value"));
        Assert.Contains("ADF Simplex", page.Find("#default-source").TextContent);
        Assert.Equal("Flatbed", page.Find("#default-source").GetAttribute("value"));
    }

    [Fact]
    public async Task EditingAndSavingDefaultsShowsGlobalDirtyStateAndLocalSuccess()
    {
        AddAnonymousServices();
        var page = Render<Settings>();

        await page.Find("#default-title").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value="Invoices" });
        Assert.Contains("Unsaved profile changes", page.Find("#profile-unsaved-banner").TextContent);
        Assert.Empty(page.FindAll("#profile-save-status"));

        await page.Find("#save-profile").ClickAsync(new());

        Assert.Empty(page.FindAll("#profile-unsaved-banner"));
        var status=page.Find("#profile-save-status");
        Assert.Equal("status",status.GetAttribute("role"));
        Assert.Equal("polite",status.GetAttribute("aria-live"));
        Assert.Contains("All profile settings saved",status.TextContent);

        await page.Find("#default-title").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value="Receipts" });
        Assert.Empty(page.FindAll("#profile-save-status"));
        Assert.Single(page.FindAll("#profile-unsaved-banner"));
    }

    [Fact]
    public async Task GeneralSavePersistsBothDirtySectionsWithOneResult()
    {
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(new DiscoveryStub());
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new SavingConfigurationStub());
        Services.AddSingleton<IPaperlessClient>(new PaperlessStub());
        var page=Render<Settings>();

        await page.Find("#paperless-url").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value="https://changed.test" });
        await page.Find("#default-title").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value="Still dirty" });
        await page.Find("#save-profile").ClickAsync(new());

        Assert.Empty(page.FindAll("#profile-unsaved-banner"));
        Assert.Contains("All profile settings saved",page.Find("#profile-save-status").TextContent);
        Assert.Single(page.FindAll(".action-status"));

        await page.Find("#reset-defaults").ClickAsync(new());
        Assert.Empty(page.FindAll("#profile-save-status"));
        Assert.Single(page.FindAll(".action-status"));
        Assert.Contains("defaults reset",page.Find("#defaults-reset-status").TextContent,StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PaperlessValidationFailureStaysBesideItsActionAndPreservesSecretInput()
    {
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(new DiscoveryStub());
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new SavingConfigurationStub(fail:true));
        Services.AddSingleton<IPaperlessClient>(new PaperlessStub());
        var page=Render<Settings>();

        await page.Find("#paperless-token").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value="do-not-announce-me" });
        await page.Find("#save-profile").ClickAsync(new());

        var status=page.Find("#profile-save-status");
        Assert.Equal("alert",status.GetAttribute("role"));
        Assert.Contains("API token is invalid",status.TextContent);
        Assert.DoesNotContain("do-not-announce-me",status.TextContent);
        Assert.Equal("do-not-announce-me",page.Find("#paperless-token").GetAttribute("value"));
        Assert.Single(page.FindAll("#profile-unsaved-banner"));
    }

    [Fact]
    public async Task PaperlessTagsUseACompactMultiSelectAndBecomeDirtyTogether()
    {
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(new DiscoveryStub());
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new AnonymousConfigurationStub());
        Services.AddSingleton<IPaperlessClient>(new MetadataPaperlessStub());
        var page=Render<Settings>();

        await page.Find("#load-paperless-choices").ClickAsync(new());
        var tags=page.Find("#default-tags");
        Assert.True(tags.HasAttribute("multiple"));
        Assert.Equal("8",tags.GetAttribute("size"));

        await tags.ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value=new[] { "1", "3" } });

        Assert.Single(page.FindAll("#profile-unsaved-banner"));
        Assert.Equal(2,page.FindAll("#default-tags option[selected]").Count);
    }


    [Theory]
    [InlineData(false, "unsupported", "default", true, false, false, "This browser does not support Web Push background notifications")]
    [InlineData(true, null, "denied", true, true, true, "Notifications are blocked by the browser")]
    [InlineData(true, null, "default", true, false, false, "Background notifications are not enabled on this server")]
    public void BackgroundNotificationsShowClearUnsupportedDeniedAndUnconfiguredStates(bool supported, string? reason, string permission,
        bool reachable, bool enabled, bool available, string diagnostic)
    {
        backgroundNotifications.Setup<string>("getState", _ => true).SetResult(BackgroundStateJson(supported, reason, permission, reachable, enabled, available));
        AddAnonymousServices();

        var page = Render<Settings>();

        page.WaitForAssertion(() => Assert.Contains(diagnostic, page.Markup));
        if (!supported || !available || permission == "denied")
        {
            var enable = page.FindAll("button").Where(button => button.TextContent.Contains("Enable background notifications")).ToArray();
            Assert.True(enable.Length == 0 || enable.Single().HasAttribute("disabled"));
        }
    }

    [Fact]
    public async Task EnablingBackgroundNotificationsUsesExplicitActionAndShowsSubscribedDevice()
    {
        var subscribed = BackgroundStateJson(true, null, "granted", true, true, true, "profile-token",
            """[{"id":"sub-1","label":"Android Chrome","createdAt":"2026-12-27T00:11:00Z","lastDeliveryFailed":false}]""", true, "sub-1");
        backgroundNotifications.Setup<string>("getState", _ => true).SetResult(BackgroundStateJson(true, null, "default", true, true, true));
        backgroundNotifications.Setup<string>("enable", _ => true).SetResult(BackgroundResultJson(subscribed));
        AddAnonymousServices();
        var page = Render<Settings>();
        page.WaitForAssertion(() => Assert.Contains("Enable background notifications", page.Markup));
        Assert.DoesNotContain(backgroundNotifications.Invocations, invocation => invocation.Identifier == "enable");

        await page.Find("#enable-background-notifications").ClickAsync(new());

        Assert.Single(backgroundNotifications.Invocations, invocation => invocation.Identifier == "enable");
        Assert.Contains("Background notifications are enabled on this device.", page.Find("#background-notification-status").TextContent);
        Assert.Contains("Android Chrome", page.Markup);
        Assert.Contains("This device", page.Markup);
        Assert.Contains("Dec 27, 2026, 1:11 AM", page.Markup);
        Assert.Contains("Disable background notifications on this device", page.Markup);
        Assert.DoesNotContain(notifications.Invocations, invocation => invocation.Identifier == "enable");
    }

    [Fact]
    public async Task BackgroundNotificationDeniedPermissionShowsActionableStateWithoutSubscribing()
    {
        backgroundNotifications.Setup<string>("getState", _ => true).SetResult(BackgroundStateJson(true, null, "default", true, true, true));
        backgroundNotifications.Setup<string>("enable", _ => true).SetResult(BackgroundResultJson(BackgroundStateJson(true, null, "denied", true, true, true), "permission-denied"));
        AddAnonymousServices();
        var page = Render<Settings>();
        page.WaitForAssertion(() => Assert.Contains("Enable background notifications", page.Markup));
        await page.Find("#enable-background-notifications").ClickAsync(new());
        Assert.Contains("Notifications are blocked by the browser", page.Find("#background-notification-status").TextContent);
        Assert.Contains("Notifications are blocked by the browser", page.Markup);
        Assert.True(page.Find("#enable-background-notifications").HasAttribute("disabled"));
    }

    [Fact]
    public async Task SubscribedDevicesRequireConfirmationToRemoveAndShowDeliveryFailureState()
    {
        var state = BackgroundStateJson(true, null, "granted", true, true, true, "profile-token",
            """[{"id":"sub-1","label":"Android Chrome","createdAt":"2026-12-27T00:11:00Z","lastDeliveryFailed":true}]""", true, "sub-1");
        var removed = BackgroundStateJson(true, null, "granted", true, true, true, "profile-token", "[]", false, null);
        backgroundNotifications.Setup<string>("getState", _ => true).SetResult(state);
        backgroundNotifications.Setup<string>("removeSubscription", _ => true).SetResult(BackgroundResultJson(removed));
        AddAnonymousServices();
        var page = Render<Settings>();
        page.WaitForAssertion(() => Assert.Contains("The last notification could not be delivered", page.Markup));
        await page.FindAll("button").Single(button => button.TextContent.Contains("Remove device")).ClickAsync(new());
        Assert.Contains("Confirm remove", page.Markup);
        await page.FindAll("button").Single(button => button.TextContent.Contains("Confirm remove")).ClickAsync(new());
        Assert.Single(backgroundNotifications.Invocations, invocation => invocation.Identifier == "removeSubscription" && invocation.Arguments[0]?.ToString() == "sub-1");
        Assert.Contains("The subscribed device was removed.", page.Find("#background-notification-status").TextContent);
        Assert.DoesNotContain("Android Chrome", page.Markup);
    }

    [Fact]
    public async Task DisablingBackgroundNotificationsUnsubscribesCurrentDevice()
    {
        var state = BackgroundStateJson(true, null, "granted", true, true, true, "profile-token",
            """[{"id":"sub-1","label":"Android Chrome","createdAt":"2026-12-27T00:11:00Z","lastDeliveryFailed":false}]""", true, "sub-1");
        var disabled = BackgroundStateJson(true, null, "granted", true, true, true, "profile-token", "[]", false, null);
        backgroundNotifications.Setup<string>("getState", _ => true).SetResult(state);
        backgroundNotifications.Setup<string>("disable", _ => true).SetResult(BackgroundResultJson(disabled));
        AddAnonymousServices();
        var page = Render<Settings>();
        page.WaitForAssertion(() => Assert.Contains("Disable background notifications on this device", page.Markup));
        await page.Find("#disable-background-notifications").ClickAsync(new());
        Assert.Single(backgroundNotifications.Invocations, invocation => invocation.Identifier == "disable");
        Assert.Contains("Background notifications are disabled on this device.", page.Find("#background-notification-status").TextContent);
        Assert.DoesNotContain("Android Chrome", page.Markup);
    }

    private void AddAnonymousServices()
    {
        Services.AddSingleton<IProfileDefaultsService>(new DefaultsStub());
        Services.AddSingleton<IScannerDiscoveryService>(new DiscoveryStub());
        Services.AddSingleton<IScanner>(new ScannerStub());
        Services.AddSingleton<IProfileServiceConfigurationService>(new AnonymousConfigurationStub());
        Services.AddSingleton<IPaperlessClient>(new PaperlessStub());
    }

    private sealed class ScannerStub : IScanner
    {
        public Task<ScannerDiscoveryResult> DiscoverAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ScannerDiscoveryResult([new("airscan:test", "Test scanner")], new("airscan:test", "Test scanner"), new(["Flatbed", "ADF Simplex"], ["Color"], [300], ["A4"])));
    }

    private sealed class AuthenticatedConfigurationStub : IProfileServiceConfigurationService
    {
        public Task<ProfileServiceConfiguration> GetAsync(CancellationToken cancellationToken=default) => Task.FromResult(new ProfileServiceConfiguration("https://profile.test", true, false, true, DateTimeOffset.UtcNow, ApiToken: "owner-secret"));
        public Task<EffectivePaperlessConfiguration> GetEffectiveAsync(CancellationToken cancellationToken=default) => Task.FromResult(new EffectivePaperlessConfiguration("https://profile.test", "stored-secret-never-rendered", PaperlessConfigurationSource.Profile, PaperlessConfigurationSource.Profile));
        public Task<ProfileServiceConfigurationResult> ValidateAndSaveAsync(ProfileServiceConfigurationInput input,CancellationToken cancellationToken=default) => throw new NotSupportedException();
        public Task DeleteAsync(CancellationToken cancellationToken=default) => throw new NotSupportedException();
    }

    private sealed class AnonymousConfigurationStub : IProfileServiceConfigurationService
    {
        public Task<ProfileServiceConfiguration> GetAsync(CancellationToken cancellationToken=default) => Task.FromResult(new ProfileServiceConfiguration("https://paperless.environment.test", true, true, false, DateTimeOffset.MinValue, true));
        public Task<EffectivePaperlessConfiguration> GetEffectiveAsync(CancellationToken cancellationToken=default) => Task.FromResult(new EffectivePaperlessConfiguration("https://paperless.environment.test", "environment-secret", PaperlessConfigurationSource.Deployment, PaperlessConfigurationSource.Deployment));
        public Task<ProfileServiceConfigurationResult> ValidateAndSaveAsync(ProfileServiceConfigurationInput input,CancellationToken cancellationToken=default) => throw new NotSupportedException();
        public Task DeleteAsync(CancellationToken cancellationToken=default) => throw new NotSupportedException();
    }
    private sealed class HttpConfigurationStub(bool readOnly) : IProfileServiceConfigurationService
    {
        public Task<ProfileServiceConfiguration> GetAsync(CancellationToken cancellationToken=default) => Task.FromResult(new ProfileServiceConfiguration("http://paperless.lan:8000", true, false, !readOnly, DateTimeOffset.MinValue, readOnly));
        public Task<EffectivePaperlessConfiguration> GetEffectiveAsync(CancellationToken cancellationToken=default) => Task.FromResult(new EffectivePaperlessConfiguration("http://paperless.lan:8000", "environment-secret", readOnly ? PaperlessConfigurationSource.Deployment : PaperlessConfigurationSource.Profile, PaperlessConfigurationSource.Deployment));
        public Task<ProfileServiceConfigurationResult> ValidateAndSaveAsync(ProfileServiceConfigurationInput input,CancellationToken cancellationToken=default) => throw new NotSupportedException();
        public Task DeleteAsync(CancellationToken cancellationToken=default) => throw new NotSupportedException();
    }
    private sealed class SavingConfigurationStub(bool fail=false) : IProfileServiceConfigurationService
    {
        private ProfileServiceConfiguration configuration=new("https://profile.test",true,false,true,DateTimeOffset.UtcNow,ApiToken:"owner-secret");
        public Task<ProfileServiceConfiguration> GetAsync(CancellationToken cancellationToken=default)=>Task.FromResult(configuration);
        public Task<EffectivePaperlessConfiguration> GetEffectiveAsync(CancellationToken cancellationToken=default)=>Task.FromResult(new EffectivePaperlessConfiguration(configuration.BaseUrl,configuration.ApiToken,PaperlessConfigurationSource.Profile,PaperlessConfigurationSource.Profile));
        public Task<ProfileServiceConfigurationResult> ValidateAndSaveAsync(ProfileServiceConfigurationInput input,CancellationToken cancellationToken=default)
        {
            if(fail)return Task.FromResult(new ProfileServiceConfigurationResult(false,["API token is invalid."],configuration,null));
            configuration=configuration with { BaseUrl=input.BaseUrl, ApiToken=input.ApiToken, UpdatedAt=DateTimeOffset.UtcNow };
            return Task.FromResult(new ProfileServiceConfigurationResult(true,[],configuration,new PaperlessMetadata([],[],[])));
        }
        public Task DeleteAsync(CancellationToken cancellationToken=default)=>Task.CompletedTask;
    }
    private sealed class DefaultsStub : IProfileDefaultsService
    {
        private static ProfileDefaults Empty => new(null,null,ScanColorMode.Color,300,null,null,null,[],DateTimeOffset.MinValue);
        public Task<ProfileDefaults> GetAsync(CancellationToken cancellationToken=default)=>Task.FromResult(Empty);
        public Task<ProfileValidation> ValidateAsync(ProfileDefaults defaults,CancellationToken cancellationToken=default)=>Task.FromResult(new ProfileValidation(true,[],defaults));
        public Task<ProfileValidation> SaveAsync(ProfileDefaults defaults,CancellationToken cancellationToken=default)=>ValidateAsync(defaults,cancellationToken);
        public Task ResetAsync(CancellationToken cancellationToken=default)=>Task.CompletedTask;
    }
    private sealed class DiscoveryStub : IScannerDiscoveryService
    {
        public Task<ScannerNetworkDiscoveryResult> DiscoverAsync(CancellationToken cancellationToken=default)=>throw new NotSupportedException();
        public Task<ScannerSelectionResult> SelectAsync(string discoveryId,CancellationToken cancellationToken=default)=>throw new NotSupportedException();
        public Task<SelectedScanner?> GetSelectedAsync(CancellationToken cancellationToken=default)=>Task.FromResult<SelectedScanner?>(null);
        public Task<IReadOnlyList<SelectedScanner>> GetSavedAsync(CancellationToken cancellationToken=default)=>Task.FromResult<IReadOnlyList<SelectedScanner>>([]);
        public Task<ScannerSelectionResult> ActivateSavedAsync(long scannerId,CancellationToken cancellationToken=default)=>throw new NotSupportedException();
        public Task<SelectedScanner> SaveSaneProfileAsync(long scannerId,ScannerDevice device,ScannerCapabilities capabilities,CancellationToken cancellationToken=default)=>throw new NotSupportedException();
    }
    private sealed class SavedScannerDiscoveryStub : IScannerDiscoveryService
    {
        private readonly SelectedScanner scanner = new(3,"Office scanner","192.0.2.10",443,"https","https://192.0.2.10/eSCL",DateTimeOffset.UtcNow,"airscan:office",["ADF"],[300]);
        public Task<ForgetScannerResult>? Pending { get; set; }
        private bool forgotten;
        public Task<IReadOnlyList<SelectedScanner>> GetSavedAsync(CancellationToken cancellationToken=default)=>Task.FromResult<IReadOnlyList<SelectedScanner>>(forgotten ? [] : [scanner]);
        public Task<SelectedScanner?> GetSelectedAsync(CancellationToken cancellationToken=default)=>Task.FromResult<SelectedScanner?>(scanner);
        public async Task<ForgetScannerResult> ForgetAsync(long scannerId,CancellationToken cancellationToken=default)
        {
            var result = Pending is null ? new ForgetScannerResult(false, scanner, "A scan is active on this scanner. Finish or cancel it, then try again.", true) : await Pending;
            forgotten = result.Succeeded;
            return result;
        }
        public Task<ScannerNetworkDiscoveryResult> DiscoverAsync(CancellationToken cancellationToken)=>throw new NotSupportedException();
        public Task<ScannerSelectionResult> SelectAsync(string discoveryId,CancellationToken cancellationToken)=>throw new NotSupportedException();
        public Task<ScannerSelectionResult> ActivateSavedAsync(long scannerId,CancellationToken cancellationToken)=>throw new NotSupportedException();
        public Task<SelectedScanner> SaveSaneProfileAsync(long scannerId,ScannerDevice device,ScannerCapabilities capabilities,CancellationToken cancellationToken)=>throw new NotSupportedException();
    }
    private sealed class AddScannerDiscoveryStub : IScannerDiscoveryService
    {
        private static readonly SelectedScanner Selected = new(7,"Test scanner","192.0.2.7",443,"https","https://192.0.2.7/eSCL",DateTimeOffset.UtcNow);
        public Task<ScannerNetworkDiscoveryResult> DiscoverAsync(CancellationToken cancellationToken=default) => Task.FromResult(new ScannerNetworkDiscoveryResult([new("test","Test scanner","192.0.2.7",443,"https","https://192.0.2.7/eSCL")],[]));
        public Task<ScannerSelectionResult> SelectAsync(string discoveryId,CancellationToken cancellationToken=default) => Task.FromResult(new ScannerSelectionResult(true,Selected));
        public Task<SelectedScanner> SaveSaneProfileAsync(long scannerId,ScannerDevice device,ScannerCapabilities capabilities,CancellationToken cancellationToken=default) => Task.FromResult(Selected with { SaneDeviceId=device.Identifier, Sources=capabilities.Sources, Resolutions=capabilities.Resolutions });
        public Task<SelectedScanner?> GetSelectedAsync(CancellationToken cancellationToken=default)=>Task.FromResult<SelectedScanner?>(null);
        public Task<IReadOnlyList<SelectedScanner>> GetSavedAsync(CancellationToken cancellationToken=default)=>Task.FromResult<IReadOnlyList<SelectedScanner>>([]);
        public Task<ScannerSelectionResult> ActivateSavedAsync(long scannerId,CancellationToken cancellationToken=default)=>throw new NotSupportedException();
    }
    private sealed class PaperlessStub : IPaperlessClient
    {
        public Task<PaperlessResult> CheckConnectivityAsync(CancellationToken cancellationToken=default)=>throw new NotSupportedException();
        public Task<(PaperlessResult Result,PaperlessMetadata? Metadata)> GetMetadataAsync(CancellationToken cancellationToken=default)=>throw new NotSupportedException();
        public Task<PaperlessResult> UploadAsync(PaperlessUploadRequest request,IProgress<int>? progress=null,CancellationToken cancellationToken=default)=>throw new NotSupportedException();
    }
    private sealed class MetadataPaperlessStub : IPaperlessClient
    {
        public Task<PaperlessResult> CheckConnectivityAsync(CancellationToken cancellationToken=default)=>Task.FromResult(new PaperlessResult(true,"ok"));
        public Task<(PaperlessResult Result,PaperlessMetadata? Metadata)> GetMetadataAsync(CancellationToken cancellationToken=default)=>Task.FromResult<(PaperlessResult,PaperlessMetadata?)>((new(true,"ok"),new([],[],[new(1,"Invoices"),new(2,"Receipts"),new(3,"Household")])));
        public Task<PaperlessResult> UploadAsync(PaperlessUploadRequest request,IProgress<int>? progress=null,CancellationToken cancellationToken=default)=>throw new NotSupportedException();
    }
}
