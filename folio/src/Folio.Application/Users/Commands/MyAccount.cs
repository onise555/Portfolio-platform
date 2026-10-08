using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Application.Users;

// The two things about your own account that only an administrator could change until now: what
// you are called and where your mail goes. A single-owner instance has no second administrator to
// ask, so "ask an administrator" meant editing yourself through the route meant for others.

public sealed record UpdateMyAccountCommand(Guid ActorId, string DisplayName) : ICommand<bool>;

public sealed record ChangeMyEmailCommand(Guid ActorId, string Email, string Password) : ICommand<bool>;

/// <summary>Your own display name. Nothing else: the role is not yours to give yourself.</summary>
public sealed class UpdateMyAccountHandler : ICommandHandler<UpdateMyAccountCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public UpdateMyAccountHandler(IUserRepository users, IUnitOfWork uow)
    {
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateMyAccountCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var renamed = actor.Value.ChangeDisplayName(c.DisplayName);
        if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>
/// Moves your own account to another address, on the strength of the current password.
///
/// <para>The password and not merely the session, because the address is where a reset link
/// goes: whoever can change it can take the account, and a session is what somebody at an
/// unlocked laptop already has. A wrong password is counted as a failed sign-in, so this route
/// cannot be used to guess one more cheaply than the login form allows.</para>
///
/// <para>No confirmation mail to the new address. The outbox could carry one, but a link that has
/// to be clicked before the change takes effect needs a pending-address state, an expiry and a
/// page to land on - and the owner proving the password is the confirmation this instance has
/// for every other change of its kind. Every other session ends, and a reset link already sent
/// to the old address stops working.</para>
/// </summary>
public sealed class ChangeMyEmailHandler : ICommandHandler<ChangeMyEmailCommand, bool>
{
    private static readonly Error CurrentPasswordRequired =
        new("auth.current_password_required", "The current password is required to change your own.");

    private readonly IUserRepository _users;
    private readonly IPasswordHasher _hasher;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public ChangeMyEmailHandler(
        IUserRepository users, IPasswordHasher hasher, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _hasher = hasher;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(ChangeMyEmailCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var user = actor.Value;

        if (user.PasswordHash is null || string.IsNullOrEmpty(c.Password)
            || _hasher.Verify(user.PasswordHash.Value, c.Password) == PasswordVerification.Failed)
        {
            if (!string.IsNullOrEmpty(c.Password))
            {
                user.RecordFailedSignIn(_clock);
                await _uow.SaveChangesAsync(ct);
            }

            return Result<bool>.Fail(CurrentPasswordRequired);
        }

        var email = EmailAddress.Create(c.Email);
        if (email.IsFailure) return Result<bool>.Fail(email.Error);

        if (email.Value != user.Email && await _users.EmailExists(email.Value.Value, ct))
            return Result<bool>.Fail(ApplicationErrors.EmailTaken);

        var changed = user.ChangeEmail(email.Value);
        if (changed.IsFailure) return Result<bool>.Fail(changed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
