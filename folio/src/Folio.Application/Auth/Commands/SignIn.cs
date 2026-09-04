using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Auth;

public sealed record SignInCommand(string Email, string Password) : ICommand<SignedInUserDto>;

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

        if (user is null || !user.CanSignIn)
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

        if (verification == PasswordVerification.SuccessRehashNeeded)
        {
            var upgraded = Domain.Users.PasswordHash.FromHashed(_hasher.Hash(c.Password!));
            if (upgraded.IsSuccess) user.SetPassword(upgraded.Value);
        }

        var recorded = user.RecordSignIn(_clock);
        if (recorded.IsFailure) return Result<SignedInUserDto>.Fail(InvalidCredentials);

        await _uow.SaveChangesAsync(ct);

        return Result<SignedInUserDto>.Ok(new SignedInUserDto(
            user.Id.Value, user.Email.Value, user.DisplayName, user.Role.ToString(),
            user.SecurityStamp));
    }
}
