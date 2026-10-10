using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Application.Users;

// The two things about your own account that only an administrator could change until now: what
// you are called and where your mail goes. A single-owner instance has no second administrator to
// ask, so "ask an administrator" meant editing yourself through the route meant for others.

public sealed record UpdateMyAccountCommand(Guid ActorId, string DisplayName) : ICommand<bool>;

/// <summary>Asks to move your own account to <paramref name="Email"/>; a link goes there and nothing moves until it is opened.</summary>
public sealed record ChangeMyEmailCommand(Guid ActorId, string Email, string Password) : ICommand<bool>;

/// <summary>Sends a link to the address the account already has, so it can be confirmed.</summary>
public sealed record ConfirmMyEmailCommand(Guid ActorId) : ICommand<bool>;

/// <summary>Drops a move that is waiting for its link; the link stops working.</summary>
public sealed record CancelEmailChangeCommand(Guid ActorId) : ICommand<bool>;

/// <summary>The link from the email, opened - by anybody holding it, signed in or not.</summary>
public sealed record ConfirmEmailCommand(string Token) : ICommand<Contracts.EmailConfirmedDto>;

/// <summary>How long a confirmation link works. A day, because it is read in a mail client, not in this tab.</summary>
public static class EmailLinks
{
    public static readonly TimeSpan ValidFor = TimeSpan.FromHours(24);
}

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
/// Asks to move your own account to another address, on the strength of the current password.
///
/// <para>The password and not merely the session, because the address is where a reset link
/// goes: whoever can change it can take the account, and a session is what somebody at an
/// unlocked laptop already has. A wrong password is counted as a failed sign-in, so this route
/// cannot be used to guess one more cheaply than the login form allows.</para>
///
/// <para>Then a link to the new address, and nothing moves until it is opened
/// (<see cref="ConfirmEmailHandler"/>). It used to move at once, on the password alone, and a
/// mistyped address took the account to a mailbox nobody reads - the next reset link went there.
/// The design sheet says "a change is confirmed from the new address", and now it is.</para>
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

        if (email.Value == user.Email)
            return Result<bool>.Fail(new Error("user.email_same", "That is the address this account already has."));

        if (await _users.EmailExists(email.Value.Value, ct))
            return Result<bool>.Fail(ApplicationErrors.EmailTaken);

        var requested = user.RequestEmailChange(email.Value, _clock, EmailLinks.ValidFor);
        if (requested.IsFailure) return Result<bool>.Fail(requested.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>
/// A link to the address the account already has. Accounts made before addresses were confirmed,
/// and accounts an administrator made, have never had anything answer at theirs; this is how the
/// owner proves it does, before a reset link has to.
/// </summary>
public sealed class ConfirmMyEmailHandler : ICommandHandler<ConfirmMyEmailCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public ConfirmMyEmailHandler(IUserRepository users, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(ConfirmMyEmailCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var requested = actor.Value.RequestEmailChange(actor.Value.Email, _clock, EmailLinks.ValidFor);
        if (requested.IsFailure) return Result<bool>.Fail(requested.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>The account stays where it is; the link already sent stops working.</summary>
public sealed class CancelEmailChangeHandler : ICommandHandler<CancelEmailChangeCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public CancelEmailChangeHandler(IUserRepository users, IUnitOfWork uow)
    {
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(CancelEmailChangeCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var cancelled = actor.Value.CancelEmailChange();
        if (cancelled.IsFailure) return Result<bool>.Fail(cancelled.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>
/// The link was opened. Found by the token alone, because the link carries nothing else - and
/// answered the same for a token that never existed as for one that was replaced, so the route
/// says nothing about which accounts are waiting.
///
/// <para>The address is asked about again here, not only when the change was requested: another
/// account can have taken it in the day the link was waiting, and the unique index would otherwise
/// answer with a crash instead of a sentence.</para>
/// </summary>
public sealed class ConfirmEmailHandler : ICommandHandler<ConfirmEmailCommand, Contracts.EmailConfirmedDto>
{
    private static readonly Error Invalid =
        new("user.email_confirmation_invalid", "This confirmation link is not valid.");

    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public ConfirmEmailHandler(IUserRepository users, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<Contracts.EmailConfirmedDto>> Handle(ConfirmEmailCommand c, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(c.Token)) return Result<Contracts.EmailConfirmedDto>.Fail(Invalid);

        var user = await _users.ByEmailConfirmation(Domain.Users.PasswordResetToken.DigestOf(c.Token.Trim()), ct);
        if (user is null) return Result<Contracts.EmailConfirmedDto>.Fail(Invalid);

        if (user.PendingEmail is { } target && target != user.Email && await _users.EmailExists(target.Value, ct))
        {
            user.CancelEmailChange();
            await _uow.SaveChangesAsync(ct);
            return Result<Contracts.EmailConfirmedDto>.Fail(ApplicationErrors.EmailTaken);
        }

        var before = user.Email;
        var confirmed = user.ConfirmEmail(c.Token.Trim(), _clock);
        if (confirmed.IsFailure)
        {
            // An expired link is cleared by the aggregate; saved, so the next one is asked for fresh.
            await _uow.SaveChangesAsync(ct);
            return Result<Contracts.EmailConfirmedDto>.Fail(confirmed.Error);
        }

        await _uow.SaveChangesAsync(ct);
        return Result<Contracts.EmailConfirmedDto>.Ok(new Contracts.EmailConfirmedDto(user.Id.Value, user.Email.Value, user.Email != before));
    }
}
