using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Portfolios;
using Folio.Domain.Users;
using Folio.Infrastructure.Notifications;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// Web push as the push services require it: a payload sealed to the browser's keys (RFC 8291)
/// and a request signed with the server's VAPID key (RFC 8292).
///
/// <para>The encryption is held to the RFC's own worked example, byte for byte - a home-made
/// cipher that only round-trips with its own decryption proves nothing about what a browser will
/// accept. The signature is verified with the public key the way a push service verifies it. And
/// a whole send is decrypted on the far side with the browser's private key, so the three pieces
/// are proved together as well as apart.</para>
/// </summary>
public static class WebPushTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Rfc8291Example();
        Vapid(clock);
        await Send(harness, clock);
    }

    /// <summary>RFC 8291 section 5: the keys, the salt and the plaintext it gives, and the message it gets.</summary>
    private static void Rfc8291Example()
    {
        Check.Section("Web push / the RFC 8291 example, byte for byte");

        var asPrivate = Base64Url.TryDecode("yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw")!;
        var asPublic = Base64Url.TryDecode("BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8")!;
        using var server = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = asPrivate,
            Q = new ECPoint { X = asPublic[1..33], Y = asPublic[33..] },
        });

        var sealedBody = WebPushCrypto.Encrypt(
            Encoding.UTF8.GetBytes("When I grow up, I want to be a watermelon"),
            "BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4",
            "BTBZMqHH6r4Tts7J_aSIgg",
            server,
            Base64Url.TryDecode("DGv6ra1nlYgDCS1FRnbzlw"));

        const string expected = "DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A_yl95bQpu6cVPTpK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN";

        Check.True(sealedBody is not null && Base64Url.Encode(sealedBody) == expected,
            sealedBody is null
                ? "the example's keys are accepted"
                : $"the sealed message is the RFC's, header and all ({Base64Url.Encode(sealedBody)[..24]}…)");

        Check.True(WebPushCrypto.Encrypt("x"u8, "not-a-key", "BTBZMqHH6r4Tts7J_aSIgg") is null,
            "a subscription key that is not a P-256 point is refused rather than sealed to");
        Check.True(WebPushCrypto.Encrypt("x"u8, "BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4", "c2hvcnQ") is null,
            "and so is an auth secret that is not sixteen bytes");
        Check.True(WebPushCrypto.Encrypt(new byte[WebPushCrypto.MaxPlaintext + 1],
                "BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4", "BTBZMqHH6r4Tts7J_aSIgg") is null,
            "and a message larger than one record");
    }

    private static void Vapid(FixedClock clock)
    {
        Check.Section("Web push / the VAPID signature a push service checks");

        var (publicKey, privateKey) = NewVapidPair();

        Check.True(VapidKeys.TryLoad("pub", "priv") is null, "keys that are not base64url P-256 are refused");
        var (otherPublic, _) = NewVapidPair();
        Check.True(VapidKeys.TryLoad(otherPublic, privateKey) is null, "and so is a public half that belongs to another key");

        using var keys = VapidKeys.TryLoad(publicKey, privateKey);
        Check.True(keys is not null, "a pair the tooling generates is accepted");
        if (keys is null) return;

        var header = keys.Authorization(new Uri("https://fcm.googleapis.com/fcm/send/abc:def"), "mailto:owner@example.com", clock.UtcNow);
        var parts = header.Split(", ");
        Check.True(parts.Length == 2 && parts[0].StartsWith("vapid t=", StringComparison.Ordinal) && parts[1] == $"k={publicKey}",
            "the header is vapid t=<token>, k=<the public key>");

        var token = parts[0]["vapid t=".Length..].Split('.');
        var claims = JsonDocument.Parse(Base64Url.TryDecode(token[1])!).RootElement;
        Check.True(claims.GetProperty("aud").GetString() == "https://fcm.googleapis.com",
            "the audience is the push service's origin, not the endpoint");
        var exp = DateTimeOffset.FromUnixTimeSeconds(claims.GetProperty("exp").GetInt64());
        Check.True(exp > clock.UtcNow && exp <= clock.UtcNow.AddHours(24),
            $"it expires inside the day RFC 8292 allows ({(exp - clock.UtcNow).TotalHours} hours)");
        Check.True(claims.GetProperty("sub").GetString() == "mailto:owner@example.com", "and names the contact");

        var q = Base64Url.TryDecode(publicKey)!;
        using var verifier = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = q[1..33], Y = q[33..] },
        });
        var signature = Base64Url.TryDecode(token[2])!;
        Check.True(signature.Length == 64 && verifier.VerifyData(
                Encoding.ASCII.GetBytes($"{token[0]}.{token[1]}"), signature,
                HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation),
            "and the ES256 signature verifies with the public key, as the push service will check it");

        var anonymous = keys.Authorization(new Uri("https://updates.push.services.mozilla.com/wpush/v2/x"), "", clock.UtcNow);
        var anonymousClaims = JsonDocument.Parse(Base64Url.TryDecode(anonymous.Split(", ")[0]["vapid t=".Length..].Split('.')[1])!).RootElement;
        Check.True(!anonymousClaims.TryGetProperty("sub", out _), "with no contact configured, no subject is invented");
    }

    private static async Task Send(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Web push / a notice, sealed, signed, and read by the browser it was for");

        var (publicKey, privateKey) = NewVapidPair();
        using var browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var browserPublic = Uncompressed(browser);
        var auth = RandomNumberGenerator.GetBytes(16);
        const string endpoint = "https://push.example/web-push-tests";

        await using (var db = harness.NewContext())
        {
            var owner = User.Register(EmailAddress.Create("web-push-owner@example.com").Value, "Owner", UserRole.Owner, clock).Value;
            var portfolio = Portfolio.Create(owner.Id, Slug.Create("web-push-owner").Value,
                Profile.Create("Owner", "Developer").Value,
                ContactInfo.Create(EmailAddress.Create("web-push-owner@example.com").Value).Value).Value;
            var settings = NotificationSettings.Create(portfolio.Id).Value;
            Check.Ok(settings.AddPushSubscription(endpoint, Base64Url.Encode(browserPublic), Base64Url.Encode(auth), clock),
                "a browser subscribes with real keys");
            Check.Ok(settings.AddPushSubscription("https://push.example/broken-keys", "p-key", "p-auth", clock),
                "and another with keys no browser could have sent");
            db.Users.Add(owner);
            db.Portfolios.Add(portfolio);
            db.NotificationSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        var options = Options.Create(new WebPushOptions { PublicKey = publicKey, PrivateKey = privateKey, Subject = "mailto:owner@example.com" });

        await using (var db = harness.NewContext())
        {
            var wire = new Capture(HttpStatusCode.Created);
            var sent = await new WebPushSender(new HttpClient(wire), options, db, clock, NullLogger<WebPushSender>.Instance)
                .Send(endpoint, "New feedback", "Nino left a question about Signal Loss.", default);
            Check.Ok(sent, "the push service takes it");

            var request = wire.Request;
            Check.True(request is not null && request.RequestUri == new Uri(endpoint), "posted to the browser's own endpoint");
            if (request is null || wire.Body is null) return;

            Check.True(request.Content!.Headers.ContentEncoding.SequenceEqual(new[] { "aes128gcm" }),
                "as aes128gcm");
            Check.True(request.Headers.TryGetValues("Authorization", out var authz)
                       && authz.Single().StartsWith("vapid t=", StringComparison.Ordinal)
                       && authz.Single().EndsWith($"k={publicKey}", StringComparison.Ordinal),
                "signed with the VAPID key the browser subscribed with");
            Check.True(request.Headers.TryGetValues("TTL", out var ttl) && ttl.Single() == "3600", "with a time to live");

            var plain = Decrypt(wire.Body, browser, browserPublic, auth);
            Check.True(plain is not null, "the browser's private key opens it");
            if (plain is null) return;

            var notice = JsonDocument.Parse(plain).RootElement;
            Check.True(notice.GetProperty("title").GetString() == "New feedback"
                       && notice.GetProperty("body").GetString() == "Nino left a question about Signal Loss."
                       && notice.GetProperty("url").GetString() == "/admin",
                "and inside is the notice itself - what the service worker shows, and where a click goes");
        }

        await using (var db = harness.NewContext())
        {
            var wire = new Capture(HttpStatusCode.Created);
            Check.Ok(await new WebPushSender(new HttpClient(wire), options, db, clock, NullLogger<WebPushSender>.Instance)
                    .Send("https://push.example/nobody-holds-this", "Subject", "Body", default),
                "an endpoint the settings no longer hold is dropped, not retried");
            Check.True(wire.Request is null, "and nothing is posted for it");

            Check.Ok(await new WebPushSender(new HttpClient(wire), options, db, clock, NullLogger<WebPushSender>.Instance)
                    .Send("https://push.example/broken-keys", "Subject", "Body", default),
                "a subscription whose keys cannot be sealed to is dropped too");
            Check.True(wire.Request is null, "with nothing posted");

            Check.Ok(await new WebPushSender(new HttpClient(new Capture(HttpStatusCode.Gone)), options, db, clock, NullLogger<WebPushSender>.Instance)
                    .Send(endpoint, "Subject", "Body", default),
                "a push service answering 410 means the browser is gone, which is not a failure to retry");
        }

        var linked = JsonDocument.Parse(WebPushSender.Payload("New feedback",
            "Tamar B. (Art director) · private note\nLoved the storyboard.\n\nOpen it in the admin: https://onise.dev/admin/feedback/7")).RootElement;
        Check.True(linked.GetProperty("url").GetString() == "https://onise.dev/admin/feedback/7"
                   && linked.GetProperty("body").GetString() == "Tamar B. (Art director) · private note. Loved the storyboard.",
            $"a notice's own link is where a click goes, and its lines are said as one ({linked.GetProperty("body").GetString()})");

        var longBody = string.Concat(Enumerable.Repeat("A sentence that goes on. ", 400));
        var payload = WebPushSender.Payload("Subject", longBody);
        Check.True(payload.Length <= WebPushCrypto.MaxPlaintext
                   && JsonDocument.Parse(payload).RootElement.GetProperty("body").GetString()!.EndsWith('…'),
            $"a notice too long for one record is cut to fit, and says so ({payload.Length} bytes)");
    }

    /// <summary>A key pair in the base64url shapes the Web Push tooling prints.</summary>
    internal static (string Public, string Private) NewVapidPair()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = key.ExportParameters(true);
        var q = new byte[65];
        q[0] = 0x04;
        p.Q.X!.CopyTo(q, 1);
        p.Q.Y!.CopyTo(q, 33);
        return (Base64Url.Encode(q), Base64Url.Encode(p.D!));
    }

    private static byte[] Uncompressed(ECDiffieHellman key)
    {
        var p = key.ExportParameters(false);
        var q = new byte[65];
        q[0] = 0x04;
        p.Q.X!.CopyTo(q, 1);
        p.Q.Y!.CopyTo(q, 33);
        return q;
    }

    /// <summary>What a browser does with an aes128gcm push message: RFC 8291 from the receiving side.</summary>
    private static byte[]? Decrypt(byte[] message, ECDiffieHellman browser, byte[] browserPublic, byte[] auth)
    {
        var salt = message[..16];
        var recordSize = BinaryPrimitives.ReadUInt32BigEndian(message.AsSpan(16, 4));
        int idLength = message[20];
        var asPublic = message[21..(21 + idLength)];
        var cipher = message[(21 + idLength)..];
        if (recordSize < 18 || cipher.Length < 17) return null;

        using var server = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = asPublic[1..33], Y = asPublic[33..] },
        });
        var secret = browser.DeriveRawSecretAgreement(server.PublicKey);
        var info = Encoding.ASCII.GetBytes("WebPush: info\0").Concat(browserPublic).Concat(asPublic).ToArray();
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, auth, info);
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
        var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));

        var plain = new byte[cipher.Length - 16];
        try
        {
            using var aes = new AesGcm(cek, 16);
            aes.Decrypt(nonce, cipher[..^16], cipher[^16..], plain);
        }
        catch (CryptographicException)
        {
            return null;
        }

        // Strip the padding: everything after the last non-zero byte, which must be the 0x02 delimiter.
        var end = plain.Length - 1;
        while (end >= 0 && plain[end] == 0) end--;
        return end >= 0 && plain[end] == 0x02 ? plain[..end] : null;
    }

    /// <summary>A push service that answers one status and keeps what it was sent.</summary>
    private sealed class Capture : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;

        public Capture(HttpStatusCode status) => _status = status;

        public HttpRequestMessage? Request { get; private set; }
        public byte[]? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(_status);
        }
    }
}
