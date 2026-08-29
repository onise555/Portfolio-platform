using Folio.Domain.Common;

namespace Folio.Domain.Users;

/// <summary>
/// A stored password verifier. The domain never sees a plaintext password and never hashes
/// one — hashing is a cryptographic concern that belongs to infrastructure, where the algorithm
/// can be upgraded without touching a single rule. All the domain guarantees is that whatever
/// it stores is not a plaintext password by accident.
/// </summary>
public sealed record PasswordHash
{
    public const int MinLength = 20;

    private PasswordHash(string value) => Value = value;

    public string Value { get; }

    public static Result<PasswordHash> FromHashed(string? hashed)
    {
        if (string.IsNullOrWhiteSpace(hashed) || hashed.Trim().Length < MinLength)
            return Result<PasswordHash>.Fail(new Error("user.password_hash",
                "The stored value is too short to be a password hash."));

        return Result<PasswordHash>.Ok(new PasswordHash(hashed.Trim()));
    }

    public override string ToString() => "<redacted>";
}
