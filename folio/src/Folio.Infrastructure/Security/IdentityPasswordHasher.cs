using Folio.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace Folio.Infrastructure.Security;

/// <summary>
/// PBKDF2-HMAC-SHA256 with a per-password salt, by way of ASP.NET Identity's hasher — the same
/// implementation the framework uses, without adopting the rest of the Identity stack and its
/// second user table. The format is versioned, so a future increase in iteration count upgrades
/// each password the next time its owner signs in.
/// </summary>
public sealed class IdentityPasswordHasher : IPasswordHasher
{
    private sealed class Subject;

    private readonly PasswordHasher<Subject> _hasher = new();
    private static readonly Subject User = new();

    public string Hash(string password) => _hasher.HashPassword(User, password);

    public PasswordVerification Verify(string hashedPassword, string providedPassword) =>
        _hasher.VerifyHashedPassword(User, hashedPassword, providedPassword) switch
        {
            PasswordVerificationResult.Success => PasswordVerification.Success,
            PasswordVerificationResult.SuccessRehashNeeded => PasswordVerification.SuccessRehashNeeded,
            _ => PasswordVerification.Failed
        };
}
