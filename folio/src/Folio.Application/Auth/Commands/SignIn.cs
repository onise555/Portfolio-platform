using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Auth;

public sealed record SignInCommand(string Email, string Password, string? TwoFactorCode = null)
    : ICommand<SignedInUserDto>;

/// <summary>
/// One failure code for every reason a sign-in can fail. Distinguishing "no such account" from
/// "wrong password" would turn the login form into an account-enumeration oracle, and the extra
/// hash on the miss path keeps the timing from doing the same thing.
/// </summary>
public sealed class SignInHandler
    : ICommandHandler<SignInCommand, SignedInUserDto>, Behaviors.IWritesOutsideTransaction
{
    private static readonly Error InvalidCredentials =
        new("auth.invalid_credentials", "Email or password is incorrect.");

    /// <summary>
    /// Told apart from a wrong password on purpose, and it does say that the password was right.
    /// That is unavoidable in any second factor - the person has to be asked for the code
    /// somehow - and it is the whole reason the second factor is worth having: knowing the
    /// password is no longer enough.
    /// </summary>
    private static readonly Error TwoFactorRequired =
        new("auth.two_factor_required", "This account needs the code from your authenticator.");

    private static readonly Error TwoFactorInvalid =
        new("auth.two_factor_invalid", "That code is not right, or it has expired.");

    private readonly IUserRepository _users;
    private readonly IPasswordHasher _hasher;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public SignInHandler(IUserRepository users, IPasswordHasher hasher, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _hasher = hasher;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<SignedInUserDto>> Handle(SignInCommand c, CancellationToken ct)
    {
        var email = EmailAddress.Create(c.Email);
        if (email.IsFailure) return Result<SignedInUserDto>.Fail(InvalidCredentials);

        var user = await _users.GetByEmail(email.Value.Value, ct);

        // A suspended account goes on to the password: see below, after it is checked.
        if (user is null || user.PasswordHash is null || user.Status == UserStatus.Deleted)
        {
            // Spend the same work as a real verification so the response time says nothing.
            _hasher.Hash(c.Password ?? string.Empty);
            return Result<SignedInUserDto>.Fail(InvalidCredentials);
        }

        // The lock is checked before the password, and answers the same thing a wrong password
        // does. Saying "this account is locked" would confirm the address exists and tell an
        // attacker their guessing is working, which is the opposite of what a lock is for.
        if (user.IsLockedOut(_clock))
        {
            _hasher.Hash(c.Password ?? string.Empty);
            return Result<SignedInUserDto>.Fail(InvalidCredentials);
        }

        var verification = _hasher.Verify(user.PasswordHash!.Value, c.Password ?? string.Empty);
        if (verification == PasswordVerification.Failed)
        {
            // Counted, and saved: a failure the transaction rolls back is a failure that never
            // happened, and a lockout that forgets is not one.
            user.RecordFailedSignIn(_clock);
            await _uow.SaveChangesAsync(ct);

            return Result<SignedInUserDto>.Fail(InvalidCredentials);
        }

        // Only now, with the password right, is a suspension told apart from a wrong password -
        // as the second factor is, and as a passkey sign-in tells it after the signature. Whoever
        // knows the password learns nothing they could use, and the person the account belongs
        // to is no longer sent to reset a password that was never the problem.
        if (user.Status == UserStatus.Suspended)
            return Result<SignedInUserDto>.Fail(ApplicationErrors.UserSuspended);

        if (verification == PasswordVerification.SuccessRehashNeeded)
        {
            var upgraded = Domain.Users.PasswordHash.FromHashed(_hasher.Hash(c.Password!));
            if (upgraded.IsSuccess) user.UpgradePasswordHash(upgraded.Value);
        }

        // The second factor, which until now nothing asked for. The account could hold a TOTP
        // secret, report TwoFactorEnabled, refuse a second enrolment and end every other session
        // when one was added - and sign-in never consulted any of it. Anyone with the password
        // got in, while the settings said the account was protected by two things.
        if (user.TwoFactorEnabled)
        {
            if (string.IsNullOrWhiteSpace(c.TwoFactorCode))
                return Result<SignedInUserDto>.Fail(TwoFactorRequired);

            // A recovery code is accepted in the same field, in place of the authenticator's:
            // the person typing it is the person whose phone is gone, and a second field for
            // them would be a second form to find while locked out. Spent on use.
            if (!Domain.Users.Totp.IsValid(user.TotpSecret, c.TwoFactorCode, _clock.UtcNow)
                && !user.RedeemRecoveryCode(c.TwoFactorCode))
            {
                // Counted like a wrong password, and for the same reason. Six digits is a million
                // guesses; an attacker who already has the password would walk through them in an
                // afternoon against an endpoint that never locked.
                user.RecordFailedSignIn(_clock);
                await _uow.SaveChangesAsync(ct);

                return Result<SignedInUserDto>.Fail(TwoFactorInvalid);
            }
        }

        var recorded = user.RecordSignIn(_clock);
        if (recorded.IsFailure) return Result<SignedInUserDto>.Fail(InvalidCredentials);

        await _uow.SaveChangesAsync(ct);

        return Result<SignedInUserDto>.Ok(new SignedInUserDto(
            user.Id.Value, user.Email.Value, user.DisplayName, user.Role.ToString(),
            user.SecurityStamp));
    }
}
