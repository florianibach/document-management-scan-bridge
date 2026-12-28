using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PaperlessScanBridge.Application.Notifications;

public sealed record VapidKeyPair(string PublicKey, string PrivateKey);

public static class WebPushProtocol
{
    private const int RecordSize = 4096;
    private const int MaximumPayloadBytes = 3052;

    public static VapidKeyPair GenerateVapidKeys()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = key.ExportParameters(includePrivateParameters: true);
        return new(Base64UrlEncode(UncompressedPoint(parameters.Q)), Base64UrlEncode(parameters.D!));
    }

    public static string CreateVapidAuthorization(string endpoint, string publicKeyBase64Url, string privateKeyBase64Url, string subject, DateTimeOffset now, int lifetimeSeconds = 43200, ECDsa? signer = null)
    {
        if (string.IsNullOrWhiteSpace(subject) || !(subject.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || subject.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("VAPID subject must be a mailto: or https:// URI.", nameof(subject));
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri) || endpointUri.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("Push endpoint must be an HTTPS URI.", nameof(endpoint));
        var publicKey = Base64UrlDecode(publicKeyBase64Url);
        var privateKey = Base64UrlDecode(privateKeyBase64Url);
        if (publicKey.Length != 65 || publicKey[0] != 0x04 || privateKey.Length != 32)
            throw new ArgumentException("Invalid VAPID key material.");

        var ownSigner = signer is null;
        var ecdsa = signer ?? ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = privateKey,
            Q = new ECPoint { X = publicKey[1..33], Y = publicKey[33..65] }
        });
        try
        {
            var header = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new { typ = "JWT", alg = "ES256" }));
            var claims = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new
            {
                aud = endpointUri.GetLeftPart(UriPartial.Authority),
                exp = now.AddSeconds(lifetimeSeconds).ToUnixTimeSeconds(),
                sub = subject
            }));
            var signingInput = header + "." + claims;
            var signature = ecdsa.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            var token = signingInput + "." + Base64UrlEncode(signature);
            return $"vapid t={token}, k={publicKeyBase64Url}";
        }
        finally
        {
            if (ownSigner) ecdsa.Dispose();
        }
    }

    public static byte[] Encrypt(string payload, string p256dhBase64Url, string authSecretBase64Url, byte[]? salt = null, ECDiffieHellman? ephemeral = null)
    {
        var plaintext = Encoding.UTF8.GetBytes(payload);
        if (plaintext.Length > MaximumPayloadBytes) throw new ArgumentException("Push payload is too large.", nameof(payload));
        var recipientPublicBytes = Base64UrlDecode(p256dhBase64Url);
        var authSecret = Base64UrlDecode(authSecretBase64Url);
        if (recipientPublicBytes.Length != 65 || recipientPublicBytes[0] != 0x04) throw new ArgumentException("Invalid recipient public key.", nameof(p256dhBase64Url));
        if (authSecret.Length != 16) throw new ArgumentException("Invalid auth secret.", nameof(authSecretBase64Url));

        using var recipient = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = recipientPublicBytes[1..33], Y = recipientPublicBytes[33..65] }
        });
        var ownEphemeral = ephemeral is null;
        var sender = ephemeral ?? ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        try
        {
            var ephemeralPublic = UncompressedPoint(sender.ExportParameters(includePrivateParameters: false).Q);
            var sharedSecret = sender.DeriveRawSecretAgreement(recipient.PublicKey);
            var info = Concat(Encoding.ASCII.GetBytes("WebPush: info\0"), recipientPublicBytes, ephemeralPublic);
            var ikm = Hkdf(authSecret, sharedSecret, info, 32);
            var actualSalt = salt ?? RandomNumberGenerator.GetBytes(16);
            if (actualSalt.Length != 16) throw new ArgumentException("Salt must be 16 bytes.", nameof(salt));
            var prk = HMACSHA256.HashData(actualSalt, ikm);
            var cek = HkdfExpand(prk, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"), 16);
            var nonce = HkdfExpand(prk, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"), 12);

            // One aes128gcm record: padding delimiter 0x02 marks the final (and only) record.
            var record = new byte[plaintext.Length + 1];
            plaintext.CopyTo(record, 0);
            record[^1] = 0x02;
            var ciphertext = new byte[record.Length + 16];
            using (var aes = new AesGcm(cek, 16))
                aes.Encrypt(nonce, record, ciphertext.AsSpan(0, record.Length), ciphertext.AsSpan(record.Length, 16));

            var header = new byte[21 + ephemeralPublic.Length];
            actualSalt.CopyTo(header, 0);
            header[16] = (byte)(RecordSize >> 24);
            header[17] = (byte)(RecordSize >> 16);
            header[18] = (byte)(RecordSize >> 8);
            header[19] = (byte)(RecordSize & 0xff);
            header[20] = (byte)ephemeralPublic.Length;
            ephemeralPublic.CopyTo(header, 21);
            return Concat(header, ciphertext);
        }
        finally
        {
            if (ownEphemeral) sender.Dispose();
        }
    }

    public static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return Convert.FromBase64String(padded);
    }

    public static string Base64UrlEncode(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static byte[] Hkdf(byte[] salt, byte[] inputKeyMaterial, byte[] info, int length)
    {
        var prk = HMACSHA256.HashData(salt, inputKeyMaterial);
        return HkdfExpand(prk, info, length);
    }

    private static byte[] HkdfExpand(byte[] prk, byte[] info, int length)
    {
        var output = new byte[length];
        var previous = Array.Empty<byte>();
        var offset = 0;
        byte counter = 1;
        while (offset < length)
        {
            var input = Concat(previous, info, [counter++]);
            previous = HMACSHA256.HashData(prk, input);
            var copy = Math.Min(previous.Length, length - offset);
            Buffer.BlockCopy(previous, 0, output, offset, copy);
            offset += copy;
        }
        return output;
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
        var length = values.Sum(value => value.Length);
        var result = new byte[length];
        var offset = 0;
        foreach (var value in values)
        {
            Buffer.BlockCopy(value, 0, result, offset, value.Length);
            offset += value.Length;
        }
        return result;
    }
}
