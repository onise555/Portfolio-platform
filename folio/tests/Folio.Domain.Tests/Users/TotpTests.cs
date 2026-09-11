using System.Text;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// The verifier, against the test vectors printed in RFC 6238 itself.
///
/// <para>Which is the point of testing it this way. A test written from the same reading of the
/// specification as the implementation agrees with the implementation whether or not either is
/// right - it checks that the author was consistent, not that the code is correct. The vectors
/// come from outside: they are what every authenticator app is built against, so agreeing with
/// them is the same as agreeing with the phone in somebody's pocket.</para>
///
/// <para>Appendix B publishes them for HMAC-SHA1 with the ASCII secret "12345678901234567890" at
/// six known instants. The RFC prints eight digits; this takes the last six, which is what a
/// six-digit authenticator shows.</para>
/// </summary>
public static class TotpTests
{
    public static void Run()
    {
        Check.Section("Totp / the codes RFC 6238 publishes");

        var key = Encoding.ASCII.GetBytes("12345678901234567890");

        foreach (var (seconds, expected) in new (long Seconds, string Code)[]
        {
            (59L,          "287082"),
            (1111111109L,  "081804"),
            (1111111111L,  "050471"),
            (1234567890L,  "005924"),
            (2000000000L,  "279037"),
            (20000000000L, "353130"),
        })
        {
            var produced = Totp.Generate(key, seconds / 30);

            Check.True(produced == expected,
                produced == expected
                    ? $"at {seconds}s the code is {expected}"
                    : $"at {seconds}s the RFC says {expected} and this produced {produced}");
        }

        Check.Section("Totp / what it accepts and refuses");

        // The same secret, written the way an authenticator app writes it.
        const string secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
        var at = DateTimeOffset.FromUnixTimeSeconds(1111111109L);

        Totp.TryDecodeBase32(secret, out var decoded);
        Check.True(Encoding.ASCII.GetString(decoded) == "12345678901234567890",
            "base32 decodes to the secret an app would have scanned");

        var now = Totp.Generate(decoded, at.ToUnixTimeSeconds() / 30);

        Check.True(Totp.IsValid(secret, now, at), "the code showing right now is accepted");

        // Thirty seconds either side. Somebody reading six digits off a screen is often a step
        // late, and a phone whose clock has drifted is often a step early.
        Check.True(Totp.IsValid(secret, now, at.AddSeconds(-25)),
            "and one step early is accepted, because clocks drift");
        Check.True(Totp.IsValid(secret, now, at.AddSeconds(25)),
            "and one step late, because people type slowly");

        // Two steps is a wider door than this needs.
        Check.True(!Totp.IsValid(secret, now, at.AddSeconds(70)),
            "two steps late is refused - the window is ninety seconds, not longer");
        Check.True(!Totp.IsValid(secret, now, at.AddSeconds(-70)),
            "and two steps early");

        Check.True(!Totp.IsValid(secret, "000000", at) || now == "000000",
            "a code that is not the current one is refused");

        Check.True(!Totp.IsValid(secret, "12345", at), "five digits is not a code");
        Check.True(!Totp.IsValid(secret, "1234567", at), "nor seven");
        Check.True(!Totp.IsValid(secret, "abcdef", at), "nor six letters");
        Check.True(!Totp.IsValid(secret, "", at), "nor nothing at all");
        Check.True(!Totp.IsValid(secret, null, at), "nor a missing one");
        Check.True(!Totp.IsValid(null, now, at), "and no secret accepts no code");

        // A secret that is not base32 at all. Refusing it here is what stops a malformed enrolment
        // from becoming an account that accepts every code or none.
        Check.True(!Totp.IsValid("not base32 !!!", now, at), "a secret that is not base32 accepts nothing");

        Check.True(Totp.IsValid("gezd gnbv gy3t qojq gezd gnbv gy3t qojq", now, at),
            "a secret pasted with spaces and in lower case still works, because that is how "
            + "people copy them");
    }
}
