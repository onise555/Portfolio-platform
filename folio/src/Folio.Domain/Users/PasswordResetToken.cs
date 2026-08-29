using System.Security.Cryptography;
using Folio.Domain.Common;

namespace Folio.Domain.Users;

/// <summary>
/// A single-use credential sent out of band. 256 bits of randomness, URL-safe, and stored only
/// as a SHA-256 digest: a database dump therefore yields nothing an attacker can redeem, which
/// is exactly the property a plaintext reset token lacks.
/// </summary>
public sealed record PasswordResetToken
{
    private PasswordResetToken(string plaintext, string digest)
    {
        Plaintext = plaintext;
        Digest = digest;
    }

    /// <summary>Shown once, to be delivered. Never persisted.</summary>
    public string Plaintext { get; }

    /// <summary>What the account actually stores.</summary>
    public string Digest { get; }

    public static PasswordResetToken Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var plaintext = Convert.ToBase64String(bytes)
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

        return new PasswordResetToken(plaintext, DigestOf(plaintext));
    }

    public static string DigestOf(string plaintext) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(plaintext)));

    /// <summary>Constant-time comparison, so the response time reveals nothing about the digest.</summary>
    public static bool Matches(string storedDigest, string providedPlaintext) =>
        CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(storedDigest),
            System.Text.Encoding.UTF8.GetBytes(DigestOf(providedPlaintext)));

    public override string ToString() => "<redacted>";
}
