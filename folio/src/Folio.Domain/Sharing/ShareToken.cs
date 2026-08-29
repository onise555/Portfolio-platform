using System.Security.Cryptography;
using Folio.Domain.Common;

namespace Folio.Domain.Sharing;

/// <summary>
/// A bearer credential: 256 bits of cryptographic randomness rendered as 43 URL-safe
/// characters. Guessing one is not feasible, so the token itself is the authorization.
/// HARDENING (stage 4): store a hash of the token rather than the token, so a database
/// leak cannot be replayed — the plaintext is shown to the owner exactly once at creation.
/// </summary>
public sealed record ShareToken
{
    private ShareToken(string value) => Value = value;

    public string Value { get; }

    public static ShareToken Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        return new ShareToken(token);
    }

    public static Result<ShareToken> FromExisting(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length < 32)
            return Result<ShareToken>.Fail(new Error("sharelink.token", "Token is too short to be valid."));
        return Result<ShareToken>.Ok(new ShareToken(value));
    }

    public override string ToString() => Value;
}
