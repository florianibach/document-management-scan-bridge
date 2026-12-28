using PaperlessScanBridge.Web;
using PaperlessScanBridge.Web.Components;
using Microsoft.EntityFrameworkCore;
using PaperlessScanBridge.Application.Configuration;
using PaperlessScanBridge.Infrastructure.Persistence;
using PaperlessScanBridge.Application.Scanning;
using PaperlessScanBridge.Infrastructure.Processes;
using PaperlessScanBridge.Infrastructure.Scanning;
using Microsoft.AspNetCore.DataProtection;
using PaperlessScanBridge.Application.Documents;
using PaperlessScanBridge.Infrastructure.Documents;
using PaperlessScanBridge.Application.Paperless;
using PaperlessScanBridge.Infrastructure.Paperless;
using PaperlessScanBridge.Application.Profiles;
using PaperlessScanBridge.Application.Notifications;
using PaperlessScanBridge.Infrastructure.Notifications;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();
builder.Services.AddAntiforgery(options => options.Cookie.Name = ".PaperlessScanBridge.Antiforgery.v2");
builder.Services.AddOptions<ScannerOptions>().BindConfiguration(ScannerOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<PaperlessOptions>().BindConfiguration(PaperlessOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<ProfileServiceOptions>().BindConfiguration(ProfileServiceOptions.SectionName).ValidateOnStart();
builder.Services.AddOptions<PersistenceOptions>().BindConfiguration(PersistenceOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<TemporaryStorageOptions>().BindConfiguration(TemporaryStorageOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<ScannerDiscoveryOptions>().BindConfiguration(ScannerDiscoveryOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<DataProtectionStorageOptions>().BindConfiguration(DataProtectionStorageOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<BackgroundNotificationsOptions>().BindConfiguration(BackgroundNotificationsOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<ProfileOptions>().BindConfiguration(ProfileOptions.SectionName).ValidateDataAnnotations()
    .Validate(o => o.Mode == ProfileMode.Anonymous || !string.IsNullOrWhiteSpace(builder.Configuration["Authentication:Oidc:Authority"]), "OIDC authority is required in OpenIdConnect profile mode.")
    .Validate(o => o.Mode == ProfileMode.Anonymous || !string.IsNullOrWhiteSpace(builder.Configuration["Authentication:Oidc:ClientId"]), "OIDC client ID is required in OpenIdConnect profile mode.")
    .Validate(o => o.Mode == ProfileMode.Anonymous || !string.IsNullOrWhiteSpace(builder.Configuration["Authentication:Oidc:ClientSecret"]), "OIDC client secret is required in OpenIdConnect profile mode.")
    .Validate(o => string.IsNullOrWhiteSpace(o.RemoteSignOutUrl) || Uri.TryCreate(o.RemoteSignOutUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps, "Remote sign-out URL must be an absolute HTTPS URL.")
    .ValidateOnStart();
var dataProtectionStorage = builder.Configuration.GetSection(DataProtectionStorageOptions.SectionName).Get<DataProtectionStorageOptions>() ?? new();
Directory.CreateDirectory(dataProtectionStorage.Path);

var profileOptions = builder.Configuration.GetSection(ProfileOptions.SectionName).Get<ProfileOptions>() ?? new();
builder.Services.AddSingleton(profileOptions);
var brandingOptions = builder.Configuration.GetSection(BrandingOptions.SectionName).Get<BrandingOptions>() ?? new();
builder.Services.AddSingleton(brandingOptions);
if (profileOptions.Mode == ProfileMode.OpenIdConnect)
{
    builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    }).AddCookie(options =>
    {
        options.Cookie.Name = ".PaperlessScanBridge.Auth.v1";
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.LoginPath = "/signin";
        options.AccessDeniedPath = "/access-denied";
    }).AddOpenIdConnect(options =>
    {
        builder.Configuration.GetSection("Authentication:Oidc").Bind(options);
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.CallbackPath = "/signin-oidc";
        options.SaveTokens = false;
        options.GetClaimsFromUserInfoEndpoint = true;
    });
    builder.Services.AddAuthorization(options => options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
}
else
{
    builder.Services.AddAuthorization();
}
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionStorage.Path))
    .SetApplicationName("PaperlessScanBridge");
builder.Services.AddSingleton(new BuildInformation(builder.Configuration["Build:Commit"] ?? "unknown"));
builder.Services.AddSingleton<IProcessRunner, SystemProcessRunner>();
builder.Services.AddSingleton<IScannerOperationGuard, ScannerOperationGuard>();
builder.Services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ScannerOptions>>().Value);
builder.Services.AddSingleton<IScanner, SaneScanner>();
builder.Services.AddSingleton<ISimplexScannerAdapter, SaneSimplexScannerAdapter>();
builder.Services.AddScoped<ISimplexScanWorkflow, SimplexScanWorkflow>();
// For resumable scans these workflows are resolved in a dedicated server-side job scope.
builder.Services.AddScoped<IManualDuplexWorkflow, ManualDuplexWorkflow>();
builder.Services.AddScoped<IPageEditingSession, PageEditingSession>();
builder.Services.AddScoped<IPdfCreationWorkflow, PdfCreationWorkflow>();
builder.Services.AddSingleton<IPdfDocumentWriter, PdfSharpDocumentWriter>();
builder.Services.AddSingleton<IScanBatchStore, FileScanBatchStore>();
builder.Services.AddScoped<IScanBatchProcessor, ScanBatchProcessor>();
builder.Services.AddScoped<IScanBatchWorkflow, ScanBatchWorkflow>();
builder.Services.AddScoped<IPaperlessUploadWorkflow, PaperlessUploadWorkflow>();
builder.Services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ProfileServiceOptions>>().Value);
builder.Services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<PaperlessOptions>>().Value);
builder.Services.AddHttpClient<IPaperlessClient, PaperlessClient>((sp, client) => client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<PaperlessOptions>>().Value.TimeoutSeconds))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("paperless-validation", (sp, client) => client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<PaperlessOptions>>().Value.TimeoutSeconds))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IPaperlessConnectionTester, PaperlessConnectionTester>();
builder.Services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<TemporaryStorageOptions>>().Value);
builder.Services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ScannerDiscoveryOptions>>().Value);
builder.Services.AddSingleton<IZeroconfBrowser, ZeroconfBrowser>();
builder.Services.AddSingleton<IScannerDiscoveryService, ScannerDiscoveryService>();
builder.Services.AddSingleton(sp =>
{
    var scanner = sp.GetRequiredService<ScannerOptions>();
    var discovery = sp.GetRequiredService<ScannerDiscoveryOptions>();
    return new ScannerSetupOperationGate(TimeSpan.FromSeconds(2 * scanner.TimeoutSeconds
        + 2 * Math.Max(discovery.TimeoutSeconds, discovery.ValidationTimeoutSeconds) + 30));
});
builder.Services.AddSingleton<ISelectedScannerRepository, SelectedScannerRepository>();
builder.Services.AddSingleton<IProfileDefaultsRepository, ProfileDefaultsRepository>();
builder.Services.AddSingleton<IUserProfileRepository, UserProfileRepository>();
builder.Services.AddSingleton<IProfileServiceConfigurationRepository, ProfileServiceConfigurationRepository>();
builder.Services.AddSingleton<IScanSessionOwnerRepository, ScanSessionOwnerRepository>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IBackgroundNotificationKeyProvider, VapidKeyStore>();
builder.Services.AddSingleton<IPushSubscriptionRepository, PushSubscriptionRepository>();
builder.Services.AddSingleton<IBackgroundNotificationDeliveryRepository, BackgroundNotificationDeliveryRepository>();
builder.Services.AddSingleton<IBackgroundNotificationSubscriptionService>(sp => new BackgroundNotificationSubscriptionService(
    sp.GetRequiredService<IPushSubscriptionRepository>(),
    sp.GetRequiredService<IBackgroundNotificationKeyProvider>(),
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<BackgroundNotificationsOptions>>().Value,
    sp.GetRequiredService<TimeProvider>()));
builder.Services.AddHttpClient(WebPushNotificationSender.HttpClientName, (sp, client) =>
    client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<BackgroundNotificationsOptions>>().Value.RequestTimeoutSeconds))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<IPushNotificationSender, WebPushNotificationSender>();
builder.Services.AddSingleton<IBackgroundNotificationDispatcher, BackgroundNotificationDispatcher>();
builder.Services.AddSingleton<BackgroundNotificationQueue>();
builder.Services.AddSingleton<IBackgroundNotificationTrigger>(sp => sp.GetRequiredService<BackgroundNotificationQueue>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<BackgroundNotificationQueue>());
builder.Services.AddScoped<ICurrentProfileAccessor, CurrentProfileAccessor>();
builder.Services.AddScoped<ScanJobProfile>();
builder.Services.AddSingleton<ScanSessions>();
builder.Services.AddScoped<IProfileDefaultsService, ProfileDefaultsService>();
builder.Services.AddScoped<IProfileServiceConfigurationService, ProfileServiceConfigurationService>();
builder.Services.AddScoped<IScanSessionAccessService, ScanSessionAccessService>();
builder.Services.AddSingleton<ISaneAirscanConfigurationWriter, SaneAirscanConfigurationWriter>();
builder.Services.AddSingleton<IScannerEndpointValidator, EsclScannerEndpointValidator>();
builder.Services.AddHttpClient("escl-validation").ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
var persistence = builder.Configuration.GetSection(PersistenceOptions.SectionName).Get<PersistenceOptions>() ?? new();
var databasePath = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(persistence.ConnectionString).DataSource;
if (!string.IsNullOrWhiteSpace(Path.GetDirectoryName(databasePath))) Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
var temporaryStorage = builder.Configuration.GetSection(TemporaryStorageOptions.SectionName).Get<TemporaryStorageOptions>() ?? new();
Directory.CreateDirectory(temporaryStorage.Path);
builder.Services.AddDbContextFactory<BridgeDbContext>(options => options.UseSqlite(persistence.ConnectionString));
builder.Services.AddHealthChecks()
    .AddCheck<DeploymentReadinessHealthCheck>("deployment_readiness", tags: ["ready"]);

var app = builder.Build();
var paperlessOptions = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<PaperlessOptions>>().Value;
var profileServiceOptions = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ProfileServiceOptions>>().Value;
if (profileOptions.Mode == ProfileMode.OpenIdConnect && !string.IsNullOrWhiteSpace(paperlessOptions.ApiToken) && !profileServiceOptions.AllowDeploymentTokenFallback)
    app.Logger.LogWarning("PAPERLESS_TOKEN is configured but authenticated-profile deployment-token fallback is disabled. The secret remains reserved and is not exposed; profile owners must save their own token.");

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseForwardedHeaders();
// Always revalidate the worker and manifest so a long-lived installation receives updates.
app.Use(async (context, next) =>
{
    if (context.Request.Path == "/scanNotificationServiceWorker.js" || context.Request.Path == "/manifest.webmanifest")
        context.Response.OnStarting(() => { context.Response.Headers.CacheControl = "no-cache"; return Task.CompletedTask; });
    await next();
});
var manifestDocument = PwaManifest.Create(PwaManifest.LoadTemplate(app.Environment.WebRootPath), brandingOptions);
app.Use(async (context, next) =>
{
    if (context.Request.Path == "/manifest.webmanifest" && HttpMethods.IsGet(context.Request.Method))
    {
        context.Response.ContentType = "application/manifest+json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-cache";
        await context.Response.WriteAsync(manifestDocument);
        return;
    }
    await next();
});
if (profileOptions.Mode == ProfileMode.OpenIdConnect) { app.UseAuthentication(); app.UseAuthorization(); }
app.UseAntiforgery();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BridgeDbContext>>();
    await using var context = await db.CreateDbContextAsync();
    await context.Database.MigrateAsync();
    app.Services.GetRequiredService<ScanSessions>().RecoverInterruptedJobs();
    if (profileOptions.LegacyDefaultsMigration == LegacyDefaultsMigrationMode.Reset)
    {
        await context.ProfileDefaults.Where(x => x.ProfileId == "anonymous").ExecuteDeleteAsync();
    }
    if (!app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<BackgroundNotificationsOptions>>().Value.Enabled)
        await app.Services.GetRequiredService<IBackgroundNotificationSubscriptionService>().RemoveAllAsync();
    var selectedRepository = scope.ServiceProvider.GetRequiredService<ISelectedScannerRepository>();
    var selected = await selectedRepository.GetAsync(CancellationToken.None);
    if (selected is not null) await scope.ServiceProvider.GetRequiredService<ISaneAirscanConfigurationWriter>().WriteAsync(selected, CancellationToken.None);
}

var publicPwaAssets = new HashSet<string>(StringComparer.Ordinal)
{
    "/manifest.webmanifest", "/pwa.js", "/scanNotificationServiceWorker.js", "/backgroundNotifications.js", "/browserTime.js",
    "/icons/scan-bridge.svg", "/icons/scan-bridge-180.png", "/icons/scan-bridge-192.png",
    "/icons/scan-bridge-512.png", "/icons/scan-bridge-maskable-512.png"
};
app.MapStaticAssets().Add(endpoint =>
{
    // Manifest and worker requests may omit credentials. No application data is public here.
    if (endpoint is RouteEndpointBuilder route && route.RoutePattern.RawText is { } path && publicPwaAssets.Contains("/" + path.TrimStart('/')))
        endpoint.Metadata.Add(new Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute());
});
var components = app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();
if (profileOptions.Mode == ProfileMode.OpenIdConnect) components.RequireAuthorization();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapGet("/signin", () => Results.Challenge(new Microsoft.AspNetCore.Authentication.AuthenticationProperties { RedirectUri = "/" }, [OpenIdConnectDefaults.AuthenticationScheme])).AllowAnonymous();
app.MapPost("/signout", (HttpContext context, Microsoft.Extensions.Options.IOptions<ProfileOptions> options, ILoggerFactory loggerFactory,
    ICurrentProfileAccessor currentProfile, IBackgroundNotificationSubscriptionService notifications) =>
    LocalSignOutEndpoint.SignOutAsync(context, options, loggerFactory, currentProfile, notifications));
BackgroundNotificationEndpoints.Map(app);
app.MapGet("/signed-out", () => Results.Content("""<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>Signed out · Document Scan Bridge</title><style>body{margin:0;background:#F8FAFC;color:#0F172A;font-family:Inter,"Helvetica Neue",Arial,sans-serif}main{max-width:34rem;margin:12vh auto;padding:2rem;background:#fff;border:1px solid #E2E8F0;border-top:4px solid #06B6D4;border-radius:1rem;box-shadow:0 .5rem 1.5rem rgba(15,23,42,.08)}h1{margin:.25rem 0 .75rem;letter-spacing:-.02em}.brand{display:flex;align-items:center;gap:.6rem;font-weight:750;letter-spacing:-.02em}.brand svg{width:2.25rem;height:2.25rem}.status{margin:1rem 0;padding:.85rem 1rem;border-radius:.75rem;background:#CCFBF1;color:#115E59;border-left:.3rem solid #0D9488}.btn{display:inline-block;padding:.7rem 1.1rem;border-radius:.65rem;background:#0F172A;color:#F8FAFC;text-decoration:none;font-weight:650}.btn:hover{background:#1E293B}.btn:focus-visible{outline:3px solid #06B6D4;outline-offset:2px}</style></head><body><main><div class="brand"><svg viewBox="0 0 512 512" aria-hidden="true"><rect width="512" height="512" rx="112" fill="#0F172A"/><path d="M202 100h82l44 44v184q0 18-18 18H202q-18 0-18-18V118q0-18 18-18Z" fill="#F8FAFC"/><path d="M184 232h144v96q0 18-18 18H202q-18 0-18-18Z" fill="#06B6D4" opacity=".14"/><path d="M284 100v44h44Z" fill="#CBD5E1"/><line x1="118" y1="232" x2="394" y2="232" stroke="#06B6D4" stroke-width="13" stroke-linecap="round"/><g fill="none" stroke-linecap="round"><path d="M150 374v-60M190 374v-92M322 374v-92M362 374v-60" stroke="#F8FAFC" stroke-width="10"/><path d="M100 374Q256 150 412 374" stroke="#F8FAFC" stroke-width="16"/><path d="M166 374Q256 234 346 374" stroke="#06B6D4" stroke-width="14"/><path d="M100 374h120M292 374h120" stroke="#F8FAFC" stroke-width="14"/></g><circle cx="240" cy="374" r="7" fill="#F8FAFC"/><circle cx="272" cy="374" r="7" fill="#F8FAFC"/></svg><span>document scan bridge</span></div><h1>Signed out</h1><div class="status">You have been signed out of Document Scan Bridge. If the identity provider was unavailable, the local session was still ended safely.</div><a class="btn" href="/signin">Sign in again</a></main></body></html>""", "text/html")).AllowAnonymous();
app.MapGet("/api/scanners", async (IScannerDiscoveryService discovery, ScannerSetupOperationGate operations, CancellationToken cancellationToken) =>
{
    using var operation = operations.TryBegin(cancellationToken);
    if (operation is null) return ScannerSetupEndpoints.Busy();
    try { return Results.Ok(await discovery.DiscoverAsync(operation.Token)); }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return Results.StatusCode(504); }
});
app.MapGet("/api/scanners/selected", async (IScannerDiscoveryService discovery, CancellationToken cancellationToken) =>
    await discovery.GetSelectedAsync(cancellationToken) is { } selected ? Results.Ok(selected) : Results.NotFound());
app.MapPost("/api/scanners/{discoveryId}/select", async (string discoveryId, IScannerDiscoveryService discovery, ScannerSetupOperationGate operations, CancellationToken cancellationToken) =>
{
    using var operation = operations.TryBegin(cancellationToken);
    if (operation is null) return ScannerSetupEndpoints.Busy();
    try
    {
        var result = await discovery.SelectAsync(discoveryId, operation.Token);
        return result.Succeeded ? Results.Ok(result.Scanner) : Results.BadRequest(new { result.Diagnostic });
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return Results.StatusCode(504); }
});
app.MapGet("/api/scan-sessions/{sessionId:guid}/pages/{fileName}", async (Guid sessionId, string fileName, TemporaryStorageOptions storage, IScanSessionAccessService access, HttpContext http) =>
{
    http.Response.Headers.CacheControl = "no-store";
    if (!await access.CanAccessAsync(sessionId)) return Results.NotFound();
    if (Path.GetFileName(fileName) != fileName || !fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return Results.BadRequest();
    var root = Path.Combine(Path.GetFullPath(storage.Path), sessionId.ToString("N"));
    var direct = Path.Combine(root, fileName);
    var ordered = Path.Combine(root, "ordered", fileName);
    var path = File.Exists(direct) ? direct : ordered;
    return File.Exists(path) ? Results.File(path, "image/png", enableRangeProcessing: true) : Results.NotFound();
});
app.MapGet("/api/scan-sessions/{sessionId:guid}/document", async (Guid sessionId, TemporaryStorageOptions storage, IScanSessionAccessService access, HttpContext http) =>
{
    http.Response.Headers.CacheControl = "no-store";
    if (!await access.CanAccessAsync(sessionId)) return Results.NotFound();
    var path = Path.Combine(Path.GetFullPath(storage.Path), sessionId.ToString("N"), "document.pdf");
    return File.Exists(path) ? Results.File(path, "application/pdf", "scan.pdf", enableRangeProcessing: true) : Results.NotFound();
});
app.MapGet("/api/scan-sessions/{sessionId:guid}/documents/{documentId:guid}", async (Guid sessionId, Guid documentId, TemporaryStorageOptions storage, IScanSessionAccessService access, ScanSessions sessions, HttpContext http) =>
{
    http.Response.Headers.CacheControl = "no-store";
    if (!await access.CanAccessAsync(sessionId) || !await sessions.ContainsDocumentAsync(sessionId, documentId, http.RequestAborted)) return Results.NotFound();
    var path = Path.Combine(Path.GetFullPath(storage.Path), documentId.ToString("N"), "document.pdf");
    return File.Exists(path) ? Results.File(path, "application/pdf", $"scan-document-{documentId:N}.pdf", enableRangeProcessing: true) : Results.NotFound();
});

app.Run();

public sealed record BuildInformation(string Commit);
