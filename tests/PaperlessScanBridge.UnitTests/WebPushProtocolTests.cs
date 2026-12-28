using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PaperlessScanBridge.Application.Notifications;
using PaperlessScanBridge.Application.Scanning;

namespace PaperlessScanBridge.UnitTests;

public sealed class WebPushProtocolTests
{
    [Fact]
    public void VapidKeysAreValidUncompressedP256Material()
    {
        var keys = WebPushProtocol.GenerateVapidKeys();
        Assert.Equal(65, WebPushProtocol.Base64UrlDecode(keys.PublicKey).Length);
        Assert.Equal(0x04, WebPushProtocol.Base64UrlDecode(keys.PublicKey)[0]);
        Assert.Equal(32, WebPushProtocol.Base64UrlDecode(keys.PrivateKey).Length);
    }

    [Fact]
    public void VapidAuthorizationHasValidEs256SignatureAudienceAndExpiry()
    {
        var keys = WebPushProtocol.GenerateVapidKeys();
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var authorization = WebPushProtocol.CreateVapidAuthorization("https://push.example.test/send/abc", keys.PublicKey, keys.PrivateKey, "mailto:ops@example.test", now);

        Assert.StartsWith("vapid t=", authorization);
        Assert.EndsWith(", k=" + keys.PublicKey, authorization);
        var token = authorization["vapid t=".Length..authorization.IndexOf(", k=", StringComparison.Ordinal)];
        var parts = token.Split('.');
        Assert.Equal(3, parts.Length);
        var header = JsonDocument.Parse(WebPushProtocol.Base64UrlDecode(parts[0])).RootElement;
        Assert.Equal("JWT", header.GetProperty("typ").GetString());
        Assert.Equal("ES256", header.GetProperty("alg").GetString());
        var claims = JsonDocument.Parse(WebPushProtocol.Base64UrlDecode(parts[1])).RootElement;
        Assert.Equal("https://push.example.test", claims.GetProperty("aud").GetString());
        Assert.Equal(now.AddHours(12).ToUnixTimeSeconds(), claims.GetProperty("exp").GetInt64());
        Assert.Equal("mailto:ops@example.test", claims.GetProperty("sub").GetString());

        var publicBytes = WebPushProtocol.Base64UrlDecode(keys.PublicKey);
        using var verifier = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = publicBytes[1..33], Y = publicBytes[33..65] }
        });
        Assert.True(verifier.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), WebPushProtocol.Base64UrlDecode(parts[2]),
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        var tampered = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
        tampered[0] ^= 0x01;
        Assert.False(verifier.VerifyData(tampered, WebPushProtocol.Base64UrlDecode(parts[2]),
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    [Fact]
    public void VapidAuthorizationRejectsInvalidSubject()
    {
        var keys = WebPushProtocol.GenerateVapidKeys();
        Assert.Throws<ArgumentException>(() => WebPushProtocol.CreateVapidAuthorization("https://push.example.test/x", keys.PublicKey, keys.PrivateKey, "http://not-allowed.test", DateTimeOffset.UtcNow));
    }

    [Fact]
    public void EncryptedPayloadUsesAes128GcmAndDecryptsWithReceiverKeys()
    {
        using var receiver = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var receiverPublic = UncompressedPoint(receiver.ExportParameters(false).Q);
        var p256dh = WebPushProtocol.Base64UrlEncode(receiverPublic);
        var authSecret = RandomNumberGenerator.GetBytes(16);
        var auth = WebPushProtocol.Base64UrlEncode(authSecret);
        var payload = "{\"title\":\"Scan completed\",\"body\":\"Open Scan Bridge to review the pages.\"}";

        var body = WebPushProtocol.Encrypt(payload, p256dh, auth);

        Assert.Equal(16 + 4 + 1 + 65, 86);
        var salt = body[..16];
        Assert.Equal(4096, (body[16] << 24) | (body[17] << 16) | (body[18] << 8) | body[19]);
        Assert.Equal(65, body[20]);
        var ephemeralPublic = body[21..(21 + 65)];
        var ciphertext = body[(21 + 65)..];
        using var sender = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = ephemeralPublic[1..33], Y = ephemeralPublic[33..65] }
        });
        var shared = receiver.DeriveRawSecretAgreement(sender.PublicKey);
        var info = Concat(Encoding.ASCII.GetBytes("WebPush: info\0"), receiverPublic, ephemeralPublic);
        var ikm = Hkdf(authSecret, shared, info, 32);
        var prk = HMACSHA256.HashData(salt, ikm);
        var cek = HkdfExpand(prk, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"), 16);
        var nonce = HkdfExpand(prk, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"), 12);
        var plaintext = new byte[ciphertext.Length - 16];
        using (var aes = new AesGcm(cek, 16))
            aes.Decrypt(nonce, ciphertext.AsSpan(0, plaintext.Length), ciphertext.AsSpan(plaintext.Length, 16), plaintext);
        Assert.Equal(0x02, plaintext[^1]);
        Assert.Equal(payload, Encoding.UTF8.GetString(plaintext[..^1]));
    }

    [Fact]
    public void NotificationEventsUseStableKeysForDuplicatesAndDistinctTimeoutDecisions()
    {
        var session = Guid.NewGuid();
        var updated = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var first = BackgroundNotificationEvents.FromSnapshots("profile-a", session,
            new ScanJobSnapshot(session, ScanJobState.AwaitingUserDecision, 0, "secret filename.pdf", updated, 1), null);
        var duplicate = BackgroundNotificationEvents.FromSnapshots("profile-a", session,
            new ScanJobSnapshot(session, ScanJobState.AwaitingUserDecision, 0, "secret filename.pdf", updated, 1), null);
        var second = BackgroundNotificationEvents.FromSnapshots("profile-a", session,
            new ScanJobSnapshot(session, ScanJobState.AwaitingUserDecision, 0, "secret filename.pdf", updated, 2), null);

        Assert.Single(first);
        Assert.Equal(first[0].EventKey, duplicate[0].EventKey);
        Assert.NotEqual(first[0].EventKey, second[0].EventKey);
        Assert.DoesNotContain("secret", first[0].Body, StringComparison.OrdinalIgnoreCase);
        Assert.Equal($"scan-{session:N}", first[0].Tag);
        Assert.Equal($"/scan/{session:D}", first[0].Url);
    }

    [Fact]
    public void NotificationEventsCoverRequiredSimplexAndDuplexTransitionsWithoutSensitiveText()
    {
        var session = Guid.NewGuid();
        var updated = DateTimeOffset.UtcNow;
        Assert.Empty(BackgroundNotificationEvents.FromSnapshots("p", session, new ScanJobSnapshot(session, ScanJobState.Running, 0, "x", updated), null));
        Assert.Empty(BackgroundNotificationEvents.FromSnapshots("p", session, new ScanJobSnapshot(session, ScanJobState.RunningLong, 0, "x", updated), null));
        Assert.Equal("Scan completed", Assert.Single(BackgroundNotificationEvents.FromSnapshots("p", session, new ScanJobSnapshot(session, ScanJobState.Completed, 1, "x", updated), null)).Title);
        Assert.Equal("Scan failed", Assert.Single(BackgroundNotificationEvents.FromSnapshots("p", session, new ScanJobSnapshot(session, ScanJobState.Failed, 0, "x", updated), null)).Title);

        Assert.Equal("Flip the stack", Assert.Single(BackgroundNotificationEvents.FromSnapshots("p", session, null, new ManualDuplexSnapshot(session, ManualDuplexState.AwaitingFlipConfirmation, 2, 0, 0, "x", updated))).Title);
        Assert.Equal("Duplex scan needs a decision", Assert.Single(BackgroundNotificationEvents.FromSnapshots("p", session, null, new ManualDuplexSnapshot(session, ManualDuplexState.PageCountMismatch, 2, 1, 0, "x", updated))).Title);
        Assert.Equal("Duplex scan failed", Assert.Single(BackgroundNotificationEvents.FromSnapshots("p", session, null, new ManualDuplexSnapshot(session, ManualDuplexState.Failed, 0, 0, 0, "x", updated))).Title);
        Assert.Equal("Duplex scan completed", Assert.Single(BackgroundNotificationEvents.FromSnapshots("p", session, null, new ManualDuplexSnapshot(session, ManualDuplexState.Completed, 2, 2, 4, "x", updated))).Title);
        Assert.Empty(BackgroundNotificationEvents.FromSnapshots("p", session, null, new ManualDuplexSnapshot(session, ManualDuplexState.ScanningFronts, 0, 0, 0, "x", updated)));
    }

    private static byte[] UncompressedPoint(ECPoint point)
    {
        var result = new byte[65];
        result[0] = 0x04;
        point.X!.CopyTo(result, 1);
        point.Y!.CopyTo(result, 33);
        return result;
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
            var previousInput = Concat(previous, info, [counter++]);
            previous = HMACSHA256.HashData(prk, previousInput);
            var copy = Math.Min(previous.Length, length - offset);
            Buffer.BlockCopy(previous, 0, output, offset, copy);
            offset += copy;
        }
        return output;
    }
}
