namespace Folio.Application.Abstractions;

/// <summary>
/// Hashing lives behind a port so the algorithm is an infrastructure decision. Verification
/// reports when a stored hash was produced by an older algorithm, which is what makes a silent
/// upgrade-on-login possible instead of a forced password reset for everyone.
/// </summary>
public interface IPasswordHasher
{
    string Hash(string password);

    PasswordVerification Verify(string hashedPassword, string providedPassword);
}

public enum PasswordVerification
{
    Failed,
    Success,
    SuccessRehashNeeded
}
