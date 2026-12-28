using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PaperlessScanBridge.Application.Notifications;

namespace PaperlessScanBridge.Infrastructure.Notifications;

public sealed class VapidKeyStore : IBackgroundNotificationKeyProvider
{
    public bool Available { get; }
    public string? PublicKey { get; }
    public string? PrivateKey { get; }

    public VapidKeyStore(IOptions<BackgroundNotificationsOptions> options, ILogger<VapidKeyStore>? logger = null)
    {
        logger ??= NullLogger<VapidKeyStore>.Instance;
        var value = options.Value;
        if (!value.Enabled) return;
        if (!IsValidSubject(value.VapidSubject))
        {
            logger.LogWarning("Background notifications are disabled because BackgroundNotifications:VapidSubject must be a mailto: or https:// URI.");
            return;
        }

        var explicitPublic = value.VapidPublicKey?.Trim();
        var explicitPrivate = value.VapidPrivateKey?.Trim();
        if (!string.IsNullOrEmpty(explicitPublic) || !string.IsNullOrEmpty(explicitPrivate))
        {
            if (string.IsNullOrEmpty(explicitPublic) || string.IsNullOrEmpty(explicitPrivate))
            {
                logger.LogWarning("Background notifications are disabled because both VAPID public and private keys must be configured together.");
                return;
            }
            if (!TryValidatePair(explicitPublic, explicitPrivate))
            {
                logger.LogWarning("Background notifications are disabled because the configured VAPID key pair is invalid.");
                return;
            }
            PublicKey = explicitPublic;
            PrivateKey = explicitPrivate;
            Available = true;
            return;
        }

        var path = string.IsNullOrWhiteSpace(value.VapidKeyFile) ? "data/background-notifications-vapid.json" : value.VapidKeyFile;
        try
        {
            string publicKey, privateKey;
            if (File.Exists(path))
            {
                var stored = JsonSerializer.Deserialize<VapidKeyFileContent>(File.ReadAllText(path));
                if (stored is null || !TryValidatePair(stored.PublicKey, stored.PrivateKey))
                {
                    logger.LogWarning("Background notifications are disabled because the persisted VAPID key file is invalid.");
                    return;
                }
                publicKey = stored.PublicKey;
                privateKey = stored.PrivateKey;
            }
            else
            {
                var generated = WebPushProtocol.GenerateVapidKeys();
                publicKey = generated.PublicKey;
                privateKey = generated.PrivateKey;
                var directory = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
                File.WriteAllText(temporary, JsonSerializer.Serialize(new VapidKeyFileContent(publicKey, privateKey)));
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                File.Move(temporary, path, overwrite: false);
                logger.LogInformation("Generated and stored a new VAPID key pair for background notifications at {KeyPath}", path);
            }
            PublicKey = publicKey;
            PrivateKey = privateKey;
            Available = true;
        }
        catch (Exception exception)
        {
            logger.LogWarning("Background notifications are disabled because the VAPID key file could not be read or created ({FailureType}).", exception.GetType().Name);
        }
    }

    private static bool IsValidSubject(string? value) =>
        !string.IsNullOrWhiteSpace(value) && (value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

    public static bool TryValidatePair(string publicKey, string privateKey)
    {
        try
        {
            var publicBytes = WebPushProtocol.Base64UrlDecode(publicKey);
            var privateBytes = WebPushProtocol.Base64UrlDecode(privateKey);
            if (publicBytes.Length != 65 || publicBytes[0] != 0x04 || privateBytes.Length != 32) return false;
            using var key = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                D = privateBytes,
                Q = new ECPoint { X = publicBytes[1..33], Y = publicBytes[33..65] }
            });
            var exported = key.ExportParameters(includePrivateParameters: false).Q;
            return exported.X.AsSpan().SequenceEqual(publicBytes.AsSpan(1, 32))
                && exported.Y.AsSpan().SequenceEqual(publicBytes.AsSpan(33, 32));
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    private sealed record VapidKeyFileContent(string PublicKey, string PrivateKey);
}
