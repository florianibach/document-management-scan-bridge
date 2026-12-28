using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PaperlessScanBridge.Application.Configuration;
using PaperlessScanBridge.Application.Documents;
using PaperlessScanBridge.Application.Paperless;
using PaperlessScanBridge.Application.Notifications;
using PaperlessScanBridge.Application.Profiles;
using PaperlessScanBridge.Application.Scanning;
using PaperlessScanBridge.Infrastructure.Notifications;
using PaperlessScanBridge.Infrastructure.Persistence;
using PaperlessScanBridge.Web;

namespace PaperlessScanBridge.IntegrationTests;

public sealed class BackgroundNotificationsIntegrationTests
{
    [Fact]
    public async Task RegistrationValidatesInputAndStatusNeverExposesSubscriptionSecrets()
    {
        using var fixture = new NotificationFixture();
        var service = fixture.SubscriptionService;
        var disabledOptions = new BackgroundNotificationsOptions { Enabled = false };
        var disabled = new BackgroundNotificationSubscriptionService(fixture.Repository, fixture.KeyProvider, disabledOptions);
        Assert.True((await disabled.RegisterAsync("profile-a", ValidRegistration("https://push.example.test/one"))).Unavailable);
        Assert.False((await service.RegisterAsync("profile-a", ValidRegistration("http://insecure.example.test/one"))).Succeeded);
        Assert.False((await service.RegisterAsync("profile-a", ValidRegistration("https://push.example.test/one") with { P256dh = "bad" })).Succeeded);
        var registration = ValidRegistration("https://push.example.test/one");
        var first = await service.RegisterAsync("profile-a", registration with { DeviceLabel = "Android\tChrome" });
        Assert.True(first.Succeeded);
        Assert.Equal("AndroidChrome", first.Subscription!.Label);
        Assert.Equal("AndroidChrome", first.Subscription.Label);

        var status = await service.GetStatusAsync("profile-a");
        Assert.True(status.Available);
        Assert.NotNull(status.PublicKey);
        Assert.Single(status.Subscriptions);
        var json = JsonSerializer.Serialize(status);
        Assert.DoesNotContain("push.example.test", json);
        Assert.DoesNotContain(registration.P256dh!, json);
        Assert.DoesNotContain(registration.AuthSecret!, json);
        Assert.DoesNotContain("P256dh", json);
        Assert.DoesNotContain("AuthSecret", json);
    }

    [Fact]
    public async Task SubscriptionsAreProfileIsolatedAndReassignOnlyByExplicitRegistration()
    {
        using var fixture = new NotificationFixture();
        var service = fixture.SubscriptionService;
        var endpoint = "https://push.example.test/shared";
        var first = await service.RegisterAsync("profile-a", ValidRegistration(endpoint));
        Assert.True(first.Succeeded);
        var second = await service.RegisterAsync("profile-b", ValidRegistration(endpoint) with { DeviceLabel = "Profile B browser" });
        Assert.True(second.Succeeded);
        Assert.Equal(first.Subscription!.Id, second.Subscription!.Id);
        Assert.Empty((await service.GetStatusAsync("profile-a")).Subscriptions);
        Assert.Equal("Profile B browser", Assert.Single((await service.GetStatusAsync("profile-b")).Subscriptions).Label);

        Assert.False(await service.RemoveAsync("profile-a", second.Subscription.Id));
        Assert.Single((await service.GetStatusAsync("profile-b")).Subscriptions);

        var other = await service.RegisterAsync("profile-a", ValidRegistration("https://push.example.test/profile-a"));
        Assert.True(other.Succeeded);
        Assert.False(await service.ForgetDeviceAsync("https://push.example.test/profile-a", BackgroundNotificationSubscriptionService.ProfileToken("profile-b")));
        Assert.Single((await service.GetStatusAsync("profile-a")).Subscriptions);
        Assert.True(await service.ForgetDeviceAsync("https://push.example.test/profile-a", BackgroundNotificationSubscriptionService.ProfileToken("profile-a")));
        Assert.Empty((await service.GetStatusAsync("profile-a")).Subscriptions);
        Assert.Single((await service.GetStatusAsync("profile-b")).Subscriptions);
        await service.RemoveAllForProfileAsync("profile-b");
        Assert.Empty((await service.GetStatusAsync("profile-b")).Subscriptions);
    }

    [Fact]
    public async Task DispatcherSuppressesDuplicateEventsAndNotifiesAgainAfterContinue()
    {
        using var fixture = new NotificationFixture();
        await fixture.SubscriptionService.RegisterAsync("profile-a", ValidRegistration("https://push.example.test/one"));
        var session = Guid.NewGuid();
        var first = BackgroundNotificationEvents.FromSnapshots("profile-a", session,
            new ScanJobSnapshot(session, ScanJobState.AwaitingUserDecision, 0, "x", DateTimeOffset.UtcNow, 1), null).Single();
        Assert.Equal(1, await fixture.Dispatcher.DispatchAsync(first));
        Assert.Equal(0, await fixture.Dispatcher.DispatchAsync(first));
        Assert.Single(fixture.Sender.Calls);
        Assert.Equal("Scan needs a decision", fixture.Sender.Calls[0].Message.Title);
        Assert.Equal($"scan-{session:N}", fixture.Sender.Calls[0].Message.Tag);
        Assert.Contains("Return to Scan Bridge", fixture.Sender.Calls[0].Message.Body);

        var second = BackgroundNotificationEvents.FromSnapshots("profile-a", session,
            new ScanJobSnapshot(session, ScanJobState.AwaitingUserDecision, 0, "x", DateTimeOffset.UtcNow, 2), null).Single();
        Assert.Equal(1, await fixture.Dispatcher.DispatchAsync(second));
        Assert.Equal(2, fixture.Sender.Calls.Count);
        Assert.Contains(":AwaitingUserDecision:2", second.EventKey);
    }

    [Fact]
    public async Task InvalidSubscriptionsAreRemovedAndDeliveryFailuresStayProfileScopedWithoutSecretsInLogs()
    {
        using var fixture = new NotificationFixture();
        var remove = await fixture.SubscriptionService.RegisterAsync("profile-a", ValidRegistration("https://push.example.test/remove"));
        var retry = await fixture.SubscriptionService.RegisterAsync("profile-a", ValidRegistration("https://push.example.test/retry"));
        var other = await fixture.SubscriptionService.RegisterAsync("profile-b", ValidRegistration("https://push.example.test/other"));
        fixture.Sender.Respond = (subscription, _) => subscription.Endpoint switch
        {
            "https://push.example.test/remove" => PushDeliveryResult.Remove(410),
            "https://push.example.test/retry" => PushDeliveryResult.Retry("HttpStatus", 500),
            _ => PushDeliveryResult.Delivered(201)
        };
        var session = Guid.NewGuid();
        var request = BackgroundNotificationEvents.FromSnapshots("profile-a", session,
            new ScanJobSnapshot(session, ScanJobState.Completed, 1, "x", DateTimeOffset.UtcNow), null).Single();
        Assert.Equal(0, await fixture.Dispatcher.DispatchAsync(request));
        Assert.Equal(2, fixture.Sender.Calls.Count);
        Assert.DoesNotContain(fixture.Sender.Calls, call => call.Subscription.ProfileId == "profile-b");
        var info = (await fixture.SubscriptionService.GetStatusAsync("profile-a")).Subscriptions;
        Assert.Single(info);
        Assert.Equal(retry.Subscription!.Id, info[0].Id);
        Assert.True(info[0].LastDeliveryFailed);
        Assert.False((await fixture.SubscriptionService.GetStatusAsync("profile-b")).Subscriptions.Single().LastDeliveryFailed);
        Assert.DoesNotContain(fixture.Logs.Messages, message => message.Contains("push.example.test") || message.Contains(remove.Subscription!.Id));

        fixture.Sender.Respond = (_, _) => PushDeliveryResult.Delivered(201);
        var next = BackgroundNotificationEvents.FromSnapshots("profile-a", session,
            new ScanJobSnapshot(session, ScanJobState.Failed, 0, "x", DateTimeOffset.UtcNow), null).Single();
        Assert.Equal(1, await fixture.Dispatcher.DispatchAsync(next));
        Assert.False((await fixture.SubscriptionService.GetStatusAsync("profile-a")).Subscriptions.Single().LastDeliveryFailed);
    }

    [Fact]
    public async Task BackgroundPushIsDeliveredFromServerStateWithoutAnOpenBrowser()
    {
        using var fixture = new NotificationFixture();
        using var scan = new ScanFixture();
        await fixture.SubscriptionService.RegisterAsync(scan.Owner.Id, ValidRegistration("https://push.example.test/closed-pwa"));
        var trigger = new InlineTrigger(fixture.Dispatcher);
        using var server = scan.NewServer(trigger);
        var id = await server.StartAsync(scan.Owner, ScanFixture.Settings, duplex: true);
        scan.Scanner.Release.TrySetResult();
        await WaitUntilAsync(() => fixture.Sender.Calls.Count == 1);
        Assert.Equal("Flip the stack", fixture.Sender.Calls[0].Message.Title);
        Assert.Equal($"/scan/{id:D}", fixture.Sender.Calls[0].Message.Url);
        Assert.Equal($"scan-{id:N}", fixture.Sender.Calls[0].Message.Tag);
        Assert.DoesNotContain("scanner", fixture.Sender.Calls[0].Message.Body, StringComparison.OrdinalIgnoreCase);

        var session = server.Open(scan.Owner, id)!;
        await WaitUntilAsync(() => server.List(scan.Owner).Single().Status.Contains("Front sides complete"));
        Assert.True(await session.ExecuteAsync(session.Revision, () => session.Duplex.ConfirmFlipAsync(false)));
        await WaitUntilAsync(() => fixture.Sender.Calls.Count == 2);
        Assert.Equal("Duplex scan completed", fixture.Sender.Calls[1].Message.Title);
    }

    [Fact]
    public void KeyStoreGeneratesPersistentProtectedKeyFileAndRejectsInvalidConfiguration()
    {
        var root = Path.Combine(Path.GetTempPath(), "vapid-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, "vapid.json");
            var options = Options.Create(new BackgroundNotificationsOptions { Enabled = true, VapidKeyFile = path });
            var first = new VapidKeyStore(options);
            Assert.True(first.Available);
            Assert.True(File.Exists(path));
            if (!OperatingSystem.IsWindows())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            var second = new VapidKeyStore(options);
            Assert.True(second.Available);
            Assert.Equal(first.PublicKey, second.PublicKey);
            Assert.Equal(first.PrivateKey, second.PrivateKey);

            var generated = WebPushProtocol.GenerateVapidKeys();
            var other = WebPushProtocol.GenerateVapidKeys();
            Assert.False(new VapidKeyStore(Options.Create(new BackgroundNotificationsOptions
            {
                Enabled = true, VapidPublicKey = generated.PublicKey, VapidPrivateKey = other.PrivateKey,
                VapidSubject = "mailto:ops@example.test"
            })).Available);
            Assert.False(new VapidKeyStore(Options.Create(new BackgroundNotificationsOptions
            {
                Enabled = true, VapidKeyFile = path, VapidSubject = "http://invalid"
            })).Available);
            Assert.False(new VapidKeyStore(Options.Create(new BackgroundNotificationsOptions())).Available);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task SenderBuildsEncryptedVapidRequestAndMapsPushServiceStatuses()
    {
        var generated = WebPushProtocol.GenerateVapidKeys();
        var keys = new FakeKeyProvider(generated.PublicKey, generated.PrivateKey);
        var options = new BackgroundNotificationsOptions { Enabled = true, VapidSubject = "mailto:ops@example.test" };
        using var receiver = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var receiverPublic = UncompressedPoint(receiver.ExportParameters(false).Q);
        var auth = RandomNumberGenerator.GetBytes(16);
        var subscription = new PushSubscriptionSecret("id", "profile-a", "https://push.example.test/send/1",
            WebPushProtocol.Base64UrlEncode(receiverPublic), WebPushProtocol.Base64UrlEncode(auth), "Android Chrome", DateTimeOffset.UtcNow, null, null, 0, null);
        var handler = new RecordingHandler { Status = 201 };
        var sender = new WebPushNotificationSender(new FakeHttpClientFactory(handler), Options.Create(options), keys,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero)));
        var message = new PushNotificationMessage("Scan completed", "The scan finished. Open Scan Bridge to review the pages.", "scan-" + Guid.NewGuid().ToString("N"), "/scan/123", "key:1");

        var result = await sender.SendAsync(subscription, message);
        Assert.Equal(PushDeliveryOutcome.Delivered, result.Outcome);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal(subscription.Endpoint, handler.LastRequest.RequestUri!.AbsoluteUri);
        Assert.StartsWith("vapid t=", handler.LastAuthorization);
        Assert.Equal("600", handler.LastTtl);
        Assert.Equal("high", handler.LastUrgency);
        Assert.Equal("aes128gcm", handler.LastContentEncoding);
        var decrypted = Decrypt(handler.LastBody!, receiver, receiverPublic, auth);
        var payload = JsonDocument.Parse(decrypted).RootElement;
        Assert.Equal(message.Title, payload.GetProperty("title").GetString());
        Assert.Equal(message.Body, payload.GetProperty("body").GetString());
        Assert.Equal(message.Tag, payload.GetProperty("tag").GetString());
        Assert.Equal(message.Url, payload.GetProperty("url").GetString());
        Assert.Equal(message.EventKey, payload.GetProperty("eventKey").GetString());

        handler.Status = 410;
        Assert.Equal(PushDeliveryOutcome.RemoveSubscription, (await sender.SendAsync(subscription, message)).Outcome);
        handler.Status = 500;
        var retry = await sender.SendAsync(subscription, message);
        Assert.Equal(PushDeliveryOutcome.RetryableFailure, retry.Outcome);
        Assert.Equal(500, retry.StatusCode);
    }

    [Fact]
    public async Task LocalSignOutRemovesProfileSubscriptionsBeforeClearingCookie()
    {
        using var fixture = new NotificationFixture();
        await fixture.SubscriptionService.RegisterAsync("profile-a", ValidRegistration("https://push.example.test/logout"));
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton<Microsoft.AspNetCore.Authentication.IAuthenticationService>(new RecordingAuth())
                .BuildServiceProvider()
        };
        context.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, "subject")], "Cookies"));
        var result = await LocalSignOutEndpoint.SignOutAsync(context,
            Options.Create(new ProfileOptions { Mode = ProfileMode.OpenIdConnect }),
            LoggerFactory.Create(_ => { }), new FixedProfileAccessor("profile-a"), fixture.SubscriptionService);
        await result.ExecuteAsync(context);
        Assert.Empty((await fixture.SubscriptionService.GetStatusAsync("profile-a")).Subscriptions);
    }

    private static PushSubscriptionRegistration ValidRegistration(string endpoint)
    {
        using var receiver = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return new(endpoint, WebPushProtocol.Base64UrlEncode(UncompressedPoint(receiver.ExportParameters(false).Q)),
            WebPushProtocol.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)), "Android Chrome");
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(20, timeout.Token);
    }

    private static byte[] UncompressedPoint(ECPoint point)
    {
        var result = new byte[65];
        result[0] = 0x04;
        point.X!.CopyTo(result, 1);
        point.Y!.CopyTo(result, 33);
        return result;
    }

    private static string Decrypt(byte[] body, ECDiffieHellman receiver, byte[] receiverPublic, byte[] auth)
    {
        var salt = body[..16];
        var ephemeralPublic = body[21..(21 + 65)];
        var ciphertext = body[(21 + 65)..];
        using var sender = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = ephemeralPublic[1..33], Y = ephemeralPublic[33..65] }
        });
        var shared = receiver.DeriveRawSecretAgreement(sender.PublicKey);
        var info = Concat(Encoding.ASCII.GetBytes("WebPush: info\0"), receiverPublic, ephemeralPublic);
        var ikm = Hkdf(auth, shared, info, 32);
        var prk = HMACSHA256.HashData(salt, ikm);
        var cek = HkdfExpand(prk, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"), 16);
        var nonce = HkdfExpand(prk, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"), 12);
        var plaintext = new byte[ciphertext.Length - 16];
        using (var aes = new AesGcm(cek, 16))
            aes.Decrypt(nonce, ciphertext.AsSpan(0, plaintext.Length), ciphertext.AsSpan(plaintext.Length, 16), plaintext);
        return Encoding.UTF8.GetString(plaintext[..^1]);
    }

    private static byte[] Concat(params byte[][] values)
    {
        var result = new byte[values.Sum(value => value.Length)];
        var offset = 0;
        foreach (var value in values) { Buffer.BlockCopy(value, 0, result, offset, value.Length); offset += value.Length; }
        return result;
    }

    private static byte[] Hkdf(byte[] salt, byte[] inputKeyMaterial, byte[] info, int length) =>
        HkdfExpand(HMACSHA256.HashData(salt, inputKeyMaterial), info, length);

    private static byte[] HkdfExpand(byte[] prk, byte[] info, int length)
    {
        var output = new byte[length];
        var previous = Array.Empty<byte>();
        var offset = 0;
        byte counter = 1;
        while (offset < length)
        {
            previous = HMACSHA256.HashData(prk, Concat(previous, info, [counter++]));
            var copy = Math.Min(previous.Length, length - offset);
            Buffer.BlockCopy(previous, 0, output, offset, copy);
            offset += copy;
        }
        return output;
    }

    private sealed class NotificationFixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "notify-" + Guid.NewGuid().ToString("N"));
        private readonly DbContextOptions<BridgeDbContext> options;
        private readonly FixedTimeProvider time = new(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero));
        public LoggerCapture Logs { get; } = new();
        public PushSubscriptionRepository Repository { get; }
        public VapidKeyStore KeyProvider { get; }
        public BackgroundNotificationSubscriptionService SubscriptionService { get; }
        public RecordingSender Sender { get; } = new();
        public BackgroundNotificationDispatcher Dispatcher { get; }

        public NotificationFixture()
        {
            Directory.CreateDirectory(root);
            options = new DbContextOptionsBuilder<BridgeDbContext>().UseSqlite($"Data Source={Path.Combine(root, "bridge.db")};Pooling=False").Options;
            using (var db = new BridgeDbContext(options)) db.Database.Migrate();
            var factory = new TestFactory(options);
            Repository = new PushSubscriptionRepository(factory);
            var delivery = new BackgroundNotificationDeliveryRepository(factory);
            var configuration = new BackgroundNotificationsOptions
            {
                Enabled = true, VapidSubject = "mailto:ops@example.test",
                VapidKeyFile = Path.Combine(root, "vapid.json")
            };
            KeyProvider = new VapidKeyStore(Options.Create(configuration));
            SubscriptionService = new BackgroundNotificationSubscriptionService(Repository, KeyProvider, configuration, time);
            Dispatcher = new BackgroundNotificationDispatcher(Repository, delivery, Sender, Options.Create(configuration), KeyProvider, time, new CaptureLogger<BackgroundNotificationDispatcher>(Logs));
        }

        public void Dispose()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    public sealed class ScanFixture : IDisposable
    {
        public static readonly SimplexScanSettings Settings = new("scanner", "ADF", ScanColorMode.Color, 300);
        private readonly string root = Path.Combine(Path.GetTempPath(), "notify-scan-" + Guid.NewGuid().ToString("N"));
        private readonly ServiceProvider services;
        public readonly UserProfile Owner = new("profile-a", "scan-bridge", "anonymous", "Shared", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        public readonly StubScanner Scanner = new();

        public ScanFixture()
        {
            Directory.CreateDirectory(root);
            services = new ServiceCollection()
                .AddDbContextFactory<BridgeDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(root, "bridge.db")};Pooling=False"))
                .AddSingleton(new TemporaryStorageOptions { Path = root })
                .AddSingleton(new ScannerOptions { ScanTimeoutSeconds = 1 })
                .AddSingleton<ISimplexScannerAdapter>(Scanner)
                .AddSingleton<IScanBatchProcessor>(new NoOpProcessor())
                .AddScoped<ScanJobProfile>()
                .AddScoped<ISimplexScanWorkflow, SimplexScanWorkflow>()
                .AddScoped<IManualDuplexWorkflow, ManualDuplexWorkflow>()
                .AddScoped<IPageEditingSession, PageEditingSession>()
                .BuildServiceProvider();
            using var db = services.GetRequiredService<IDbContextFactory<BridgeDbContext>>().CreateDbContext();
            db.Database.Migrate();
        }

        public ScanSessions NewServer(IBackgroundNotificationTrigger trigger) => new(
            services.GetRequiredService<IDbContextFactory<BridgeDbContext>>(),
            services.GetRequiredService<IServiceScopeFactory>(), new Lifetime(), NullLogger<ScanSessions>.Instance, null, trigger);

        public void Dispose() { services.Dispose(); if (Directory.Exists(root)) Directory.Delete(root, true); }

        private sealed class Lifetime : IHostApplicationLifetime
        {
            public CancellationToken ApplicationStarted => CancellationToken.None;
            public CancellationToken ApplicationStopping => CancellationToken.None;
            public CancellationToken ApplicationStopped => CancellationToken.None;
            public void StopApplication() { }
        }

        public sealed class StubScanner : ISimplexScannerAdapter
        {
            public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public async Task<ScanCaptureResult> CaptureAsync(string directory, SimplexScanSettings settings, CancellationToken token)
            {
                await Release.Task.WaitAsync(token);
                var files = Enumerable.Range(1, 3).Select(index => Path.Combine(directory, $"page-{index:D4}.png")).ToArray();
                foreach (var file in files) await File.WriteAllBytesAsync(file, [137, 80, 78, 71, 13, 10, 26, 10], token);
                return new(files);
            }
        }

        private sealed class NoOpProcessor : IScanBatchProcessor
        {
            public Task CreatePdfAsync(Guid session, BatchDocument document, CancellationToken token) => Task.CompletedTask;
            public Task<PaperlessResult> UploadAsync(Guid session, BatchDocument document, CancellationToken token) => Task.FromResult(new PaperlessResult(true, "ok"));
        }
    }

    private sealed class InlineTrigger(IBackgroundNotificationDispatcher dispatcher) : IBackgroundNotificationTrigger
    {
        private readonly ConcurrentQueue<Task> pending = new();
        public void Notify(BackgroundNotificationRequest request) { pending.Enqueue(dispatcher.DispatchAsync(request)); }
    }

    private sealed class RecordingSender : IPushNotificationSender
    {
        public List<(PushSubscriptionSecret Subscription, PushNotificationMessage Message)> Calls { get; } = [];
        public Func<PushSubscriptionSecret, PushNotificationMessage, PushDeliveryResult> Respond { get; set; } = (_, _) => PushDeliveryResult.Delivered(201);
        public Task<PushDeliveryResult> SendAsync(PushSubscriptionSecret subscription, PushNotificationMessage message, CancellationToken cancellationToken = default)
        {
            lock (Calls) Calls.Add((subscription, message));
            return Task.FromResult(Respond(subscription, message));
        }
    }

    private sealed class FakeKeyProvider(string publicKey, string privateKey) : IBackgroundNotificationKeyProvider
    {
        public bool Available { get; } = true;
        public string? PublicKey { get; } = publicKey;
        public string? PrivateKey { get; } = privateKey;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedProfileAccessor(string id) : ICurrentProfileAccessor
    {
        public Task<UserProfile> GetRequiredAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new UserProfile(id, "test", "subject", "Test", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
    }

    private sealed class RecordingAuth : Microsoft.AspNetCore.Authentication.IAuthenticationService
    {
        public Task<Microsoft.AspNetCore.Authentication.AuthenticateResult> AuthenticateAsync(Microsoft.AspNetCore.Http.HttpContext context, string? scheme) => Task.FromResult(Microsoft.AspNetCore.Authentication.AuthenticateResult.NoResult());
        public Task ChallengeAsync(Microsoft.AspNetCore.Http.HttpContext context, string? scheme, Microsoft.AspNetCore.Authentication.AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ForbidAsync(Microsoft.AspNetCore.Http.HttpContext context, string? scheme, Microsoft.AspNetCore.Authentication.AuthenticationProperties? properties) => Task.CompletedTask;
        public Task SignInAsync(Microsoft.AspNetCore.Http.HttpContext context, string? scheme, System.Security.Claims.ClaimsPrincipal principal, Microsoft.AspNetCore.Authentication.AuthenticationProperties? properties) => Task.CompletedTask;
        public Task SignOutAsync(Microsoft.AspNetCore.Http.HttpContext context, string? scheme, Microsoft.AspNetCore.Authentication.AuthenticationProperties? properties) => Task.CompletedTask;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public int Status { get; set; } = 201;
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastAuthorization { get; private set; }
        public string? LastTtl { get; private set; }
        public string? LastUrgency { get; private set; }
        public string? LastContentEncoding { get; private set; }
        public byte[]? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastAuthorization = request.Headers.TryGetValues("Authorization", out var auth) ? auth.Single() : null;
            LastTtl = request.Headers.TryGetValues("TTL", out var ttl) ? ttl.Single() : null;
            LastUrgency = request.Headers.TryGetValues("Urgency", out var urgency) ? urgency.Single() : null;
            LastContentEncoding = request.Content?.Headers.TryGetValues("Content-Encoding", out var encoding) == true ? encoding.Single() : null;
            LastBody = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage((System.Net.HttpStatusCode)Status);
        }
    }

    private sealed class FakeHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class TestFactory(DbContextOptions<BridgeDbContext> options) : IDbContextFactory<BridgeDbContext>
    {
        public BridgeDbContext CreateDbContext() => new(options);
    }

    private sealed class LoggerCapture
    {
        public ConcurrentQueue<string> Messages { get; } = new();
    }

    private sealed class CaptureLogger<T>(LoggerCapture capture) : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            capture.Messages.Enqueue(formatter(state, exception));
    }
}
