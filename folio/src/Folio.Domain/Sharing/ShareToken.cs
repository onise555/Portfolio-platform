using System.Security.Cryptography;
using System.Text;
using Folio.Domain.Common;

namespace Folio.Domain.Sharing;

/// <summary>
/// The stored half of a bearer credential.
///
/// <para>A share token is 256 bits of cryptographic randomness rendered as 43 URL-safe
/// characters, and the token itself is the authorization: whoever holds it gets in. Storing that
/// string is storing a password in plaintext for every link ever issued, and a database leak
/// would be directly replayable against all of them.</para>
///
/// <para>So the row holds a SHA-256 of the token, and the plaintext is returned to the owner
/// exactly once, when the link is created. Losing it means issuing a new link, which is the
/// correct consequence: a credential that can be recovered from storage is one an attacker who
/// reaches that storage can recover too.</para>
///
/// <para>A plain hash rather than a slow one, deliberately. PBKDF2 exists because passwords are
/// low-entropy and brute-forceable; the input here is 2^256 values drawn uniformly, so there is
/// nothing to brute-force and an expensive KDF would only make every link open slower. The rule
/// is about the entropy of the secret, not about the word "credential".</para>
/// </summary>
public sealed record ShareToken
{
    /// <summary>SHA-256 as lowercase hex: 64 characters, fixed, so the column stays indexable.</summary>
    public const int HashLength = 64;

    /// <summary>43 characters of base64url. Shorter than this is not one of ours.</summary>
    public const int MinPlaintextLength = 32;

    private ShareToken(string hash) => Hash = hash;

    public string Hash { get; }

    /// <summary>
    /// Mints a new token. The plaintext comes back beside the stored form because this is the
    /// only moment it exists: nothing later can recover it, by design.
    /// </summary>
    public static (ShareToken Stored, string Plaintext) Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var plaintext = Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');

        return (new ShareToken(HashOf(plaintext)), plaintext);
    }

    /// <summary>
    /// The stored form of a token somebody presented, for looking the link up. The comparison
    /// happens on the hash, in the database, so no candidate plaintext is ever held beside a
    /// stored secret.
    /// </summary>
    public static Result<ShareToken> FromPlaintext(string? plaintext)
    {
        if (string.IsNullOrWhiteSpace(plaintext) || plaintext.Trim().Length < MinPlaintextLength)
            return Result<ShareToken>.Fail(new Error("sharelink.token", "Token is too short to be valid."));

        return Result<ShareToken>.Ok(new ShareToken(HashOf(plaintext.Trim())));
    }

    /// <summary>Rehydration from a row. The value is already a hash and is not hashed again.</summary>
    public static Result<ShareToken> FromStoredHash(string? hash)
    {
        if (string.IsNullOrWhiteSpace(hash) || hash.Trim().Length != HashLength)
            return Result<ShareToken>.Fail(new Error("sharelink.token_hash",
                $"A stored token hash is {HashLength} hex characters."));

        return Result<ShareToken>.Ok(new ShareToken(hash.Trim().ToLowerInvariant()));
    }

    public override string ToString() => Hash;

    private static string HashOf(string plaintext) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(plaintext))).ToLowerInvariant();
}
