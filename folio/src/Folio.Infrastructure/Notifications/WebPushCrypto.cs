using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Folio.Infrastructure.Notifications;

/// <summary>Base64 with the URL alphabet and no padding, which is how every key and token in Web Push is written.</summary>
public static class Base64Url
{
    public static string Encode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Null for anything that is not base64url, padded or not.</summary>
    public static byte[]? TryDecode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var s = text.Trim().Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');

        try { return Convert.FromBase64String(s); }
        catch (FormatException) { return null; }
    }
}

/// <summary>
/// The application server's identity to a push service (RFC 8292): a P-256 key pair, the public
/// half given to browsers when they subscribe, the private half signing a short-lived JWT on every
/// request so the push service can tell this server from anybody else who learned the endpoint.
///
/// <para>The keys are the base64url forms the Web Push tooling produces - a 65-byte uncompressed
/// point and a 32-byte scalar - and <see cref="TryLoad"/> refuses anything else, including a pair
/// whose halves do not belong together, rather than signing tokens no push service will accept.</para>
/// </summary>
public sealed class VapidKeys : IDisposable
{
    private readonly ECDsa _signer;

    private VapidKeys(ECDsa signer, string publicKey)
    {
        _signer = signer;
        PublicKey = publicKey;
    }

    /// <summary>The public key, base64url, exactly as configured: what the browser subscribed with.</summary>
    public string PublicKey { get; }

    public static VapidKeys? TryLoad(string? publicKey, string? privateKey)
    {
        var q = Base64Url.TryDecode(publicKey);
        var d = Base64Url.TryDecode(privateKey);
        if (q is not { Length: 65 } || q[0] != 0x04 || d is not { Length: 32 }) return null;

        var signer = ECDsa.Create();
        try
        {
            signer.ImportParameters(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                D = d,
                Q = new ECPoint { X = q[1..33], Y = q[33..] },
            });

            // Import does not promise to check that the halves match on every platform; a
            // signature the public half verifies does.
            var probe = signer.SignData(q, HashAlgorithmName.SHA256);
            using var check = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = q[1..33], Y = q[33..] },
            });
            if (!check.VerifyData(q, probe, HashAlgorithmName.SHA256))
            {
                signer.Dispose();
                return null;
            }

            return new VapidKeys(signer, Base64Url.Encode(q));
        }
        catch (CryptographicException)
        {
            signer.Dispose();
            return null;
        }
    }

    /// <summary>
    /// The Authorization header for one request: <c>vapid t=&lt;jwt&gt;, k=&lt;public key&gt;</c>.
    /// The audience is the push service's origin; the token lives twelve hours, inside the
    /// twenty-four RFC 8292 allows. <paramref name="subject"/> is a mailto: or https: contact,
    /// and is left out when none is configured rather than invented.
    /// </summary>
    public string Authorization(Uri endpoint, string? subject, DateTimeOffset now)
    {
        var header = Base64Url.Encode(Encoding.UTF8.GetBytes("{\"typ\":\"JWT\",\"alg\":\"ES256\"}"));

        var claims = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["aud"] = endpoint.GetLeftPart(UriPartial.Authority),
            ["exp"] = now.AddHours(12).ToUnixTimeSeconds(),
        };
        if (!string.IsNullOrWhiteSpace(subject)) claims["sub"] = subject.Trim();

        var body = Base64Url.Encode(JsonSerializer.SerializeToUtf8Bytes(claims));
        var signingInput = Encoding.ASCII.GetBytes($"{header}.{body}");

        // JWS ES256 is r||s, 64 bytes - not the DER sequence .NET writes by default.
        var signature = _signer.SignData(signingInput, HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        return $"vapid t={header}.{body}.{Base64Url.Encode(signature)}, k={PublicKey}";
    }

    public void Dispose() => _signer.Dispose();
}

/// <summary>
/// The payload encryption Web Push requires (RFC 8291, over RFC 8188's aes128gcm): an ephemeral
/// P-256 key agreed with the browser's subscription key, mixed with the subscription's auth secret
/// and a random salt into a content key and a nonce, and the message sealed in one record.
///
/// <para>Without it a push carries no content at all - the push services refuse a body that is
/// not encrypted to the subscription - and the notification arrives as a bare wake-up. With it the
/// service worker can say what happened. The ephemeral key and the salt can be passed in, which is
/// how the RFC's own worked example is reproduced byte for byte in the tests; in production both
/// are fresh for every message.</para>
/// </summary>
public static class WebPushCrypto
{
    /// <summary>One record carries the whole message; a push payload is at most 4 KB anyway.</summary>
    public const int RecordSize = 4096;

    /// <summary>What a push service accepts, less the 86 bytes of header and 17 of tag and delimiter.</summary>
    public const int MaxPlaintext = RecordSize - 86 - 17;

    /// <summary>
    /// Null when the subscription's keys are not a P-256 point and a 16-byte secret - a browser
    /// that sent those cannot decrypt anything, and no retry changes that.
    /// </summary>
    public static byte[]? Encrypt(
        ReadOnlySpan<byte> plaintext, string? p256dh, string? auth,
        ECDiffieHellman? ephemeral = null, byte[]? salt = null)
    {
        var uaPublic = Base64Url.TryDecode(p256dh);
        var authSecret = Base64Url.TryDecode(auth);
        if (uaPublic is not { Length: 65 } || uaPublic[0] != 0x04 || authSecret is not { Length: 16 }) return null;
        if (plaintext.Length > MaxPlaintext) return null;

        var owned = ephemeral is null;
        var local = ephemeral ?? ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);

        try
        {
            using var browser = ECDiffieHellman.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = uaPublic[1..33], Y = uaPublic[33..] },
            });

            var asParameters = local.ExportParameters(false);
            var asPublic = new byte[65];
            asPublic[0] = 0x04;
            asParameters.Q.X!.CopyTo(asPublic, 1);
            asParameters.Q.Y!.CopyTo(asPublic, 33);

            var ecdhSecret = local.DeriveRawSecretAgreement(browser.PublicKey);

            // RFC 8291 3.4: the auth secret salts the agreement, keyed to both public keys.
            var keyInfo = Concat(Encoding.ASCII.GetBytes("WebPush: info\0"), uaPublic, asPublic);
            var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, ecdhSecret, 32, authSecret, keyInfo);

            // RFC 8188 2.2: the salt and the IKM give the content key and the nonce.
            var recordSalt = salt ?? RandomNumberGenerator.GetBytes(16);
            var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, recordSalt);
            var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
            var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));

            // The last (and only) record ends with the 0x02 delimiter and no further padding.
            var padded = new byte[plaintext.Length + 1];
            plaintext.CopyTo(padded);
            padded[^1] = 0x02;

            var sealedText = new byte[padded.Length];
            var tag = new byte[16];
            using (var aes = new AesGcm(cek, 16))
                aes.Encrypt(nonce, padded, sealedText, tag);

            return Concat(Header(recordSalt, asPublic), sealedText, tag);
        }
        catch (CryptographicException)
        {
            return null;
        }
        finally
        {
            if (owned) local.Dispose();
        }
    }

    /// <summary>RFC 8188 2.1: salt (16) | record size (4, big endian) | key id length (1) | key id (the sender's public key).</summary>
    private static byte[] Header(byte[] salt, byte[] keyId)
    {
        var header = new byte[16 + 4 + 1 + keyId.Length];
        salt.CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16, 4), RecordSize);
        header[20] = (byte)keyId.Length;
        keyId.CopyTo(header, 21);
        return header;
    }

    private static byte[] Concat(params byte[][] parts)
    {
        var all = new byte[parts.Sum(p => p.Length)];
        var at = 0;
        foreach (var part in parts)
        {
            part.CopyTo(all, at);
            at += part.Length;
        }
        return all;
    }
}
