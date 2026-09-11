using System.Security.Cryptography;
using System.Text;

namespace Folio.Domain.Users;

/// <summary>
/// The six digits an authenticator app shows, and whether the one somebody typed is right.
///
/// <para>RFC 6238 over RFC 4226: HMAC-SHA1 of the number of thirty-second steps since the epoch,
/// truncated to six digits. Every authenticator app implements exactly this, which is why the
/// secret can be shown once as a QR code and never travel again.</para>
///
/// <para>It is here rather than in infrastructure because it is a rule rather than a resource -
/// no clock of its own, no I/O, nothing to configure. That also makes it provable against the
/// test vectors published in the RFC, which is a stronger check than any test written from the
/// same understanding as the code.</para>
///
/// <para><b>Why this file exists at all.</b> The account could store a TOTP secret, report
/// <c>TwoFactorEnabled</c>, refuse a second enrolment, and end every other session when one was
/// added or removed. Sign-in never asked for a code. Nothing in the system could check one -
/// there was no verifier anywhere - so two-factor authentication was a switch that turned on and
/// protected nothing, which is worse than not offering it: the owner believes their account needs
/// two things to get into when it needs one.</para>
/// </summary>
public static class Totp
{
    /// <summary>Thirty seconds, which is what every authenticator app assumes.</summary>
    public static readonly TimeSpan Step = TimeSpan.FromSeconds(30);

    public const int Digits = 6;

    /// <summary>
    /// How far out of step a code may be and still be accepted, in either direction.
    ///
    /// <para>One step, so a code is good for at most ninety seconds. Phones drift, and somebody
    /// reading six digits off a screen and typing them is often a few seconds late - a window of
    /// zero would refuse honest people often enough that they would turn the feature off. Two
    /// steps either way is the other common choice and is a wider door than this needs.</para>
    /// </summary>
    public const int AllowedDrift = 1;

    /// <summary>
    /// Whether <paramref name="code"/> is a valid code for <paramref name="secret"/> at
    /// <paramref name="now"/>.
    ///
    /// <para>Constant-time comparison per candidate step: a code check that returned faster for a
    /// nearly-right code would leak the right one a digit at a time.</para>
    /// </summary>
    public static bool IsValid(string? secret, string? code, DateTimeOffset now, int drift = AllowedDrift)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(code)) return false;

        var typed = code.Trim();
        if (typed.Length != Digits || !typed.All(char.IsAsciiDigit)) return false;

        if (!TryDecodeBase32(secret, out var key)) return false;

        var step = now.ToUnixTimeSeconds() / (long)Step.TotalSeconds;

        var accepted = false;

        // Every candidate is checked even once one has matched. Returning early would make a code
        // from the previous step measurably slower to accept than one from the current step, and
        // the whole point of the fixed-time comparison below is to say nothing about which.
        for (var offset = -drift; offset <= drift; offset++)
            accepted |= FixedTimeEquals(Generate(key, step + offset), typed);

        return accepted;
    }

    /// <summary>The code for one step. Public so the test vectors in RFC 6238 can be run against it.</summary>
    public static string Generate(byte[] key, long step)
    {
        var counter = new byte[8];
        for (var i = 7; i >= 0; i--)
        {
            counter[i] = (byte)(step & 0xFF);
            step >>= 8;
        }

        // SHA-1, and the analyser is right that it is weak - for the things SHA-1 is usually used
        // for. This is not one of them. RFC 6238 specifies HMAC-SHA1, every authenticator app
        // implements that and nothing else by default, and a code is six digits valid for ninety
        // seconds. Choosing SHA-256 here would produce codes no phone in the world agrees with,
        // which is a worse security outcome than the one the rule is warning about.
#pragma warning disable CA5350 // HMAC-SHA1 is what the specification requires; see above.
        var mac = HMACSHA1.HashData(key, counter);
#pragma warning restore CA5350

        // RFC 4226 dynamic truncation: the low nibble of the last byte picks where to read four
        // bytes from, so the digits do not always come from the same place in the hash.
        var start = mac[^1] & 0x0F;

        var binary = ((mac[start] & 0x7F) << 24)
                     | ((mac[start + 1] & 0xFF) << 16)
                     | ((mac[start + 2] & 0xFF) << 8)
                     | (mac[start + 3] & 0xFF);

        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Base32 as authenticator apps write it: RFC 4648 without padding, case-insensitive, and
    /// tolerant of the spaces people paste in when they copy a secret off a screen.
    /// </summary>
    public static bool TryDecodeBase32(string secret, out byte[] key)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

        key = Array.Empty<byte>();

        var cleaned = secret.Replace(" ", "", StringComparison.Ordinal)
            .Replace("-", "", StringComparison.Ordinal)
            .TrimEnd('=')
            .ToUpperInvariant();

        if (cleaned.Length == 0) return false;

        var bytes = new List<byte>(cleaned.Length * 5 / 8);
        var buffer = 0;
        var bits = 0;

        foreach (var c in cleaned)
        {
            var value = alphabet.IndexOf(c, StringComparison.Ordinal);
            if (value < 0) return false;

            buffer = (buffer << 5) | value;
            bits += 5;

            if (bits < 8) continue;

            bits -= 8;
            bytes.Add((byte)((buffer >> bits) & 0xFF));
        }

        if (bytes.Count == 0) return false;

        key = bytes.ToArray();
        return true;
    }

    private static bool FixedTimeEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));
}
