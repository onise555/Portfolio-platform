using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Auth;

// Enrolment and withdrawal. The secret is generated outside the domain and outside these
// handlers, by whatever knows how to produce cryptographic randomness - the caller sends it,
// having shown it to the owner as a QR code, and the domain only decides whether it is usable.
//
// Enrolment also needs a code from the authenticator the secret was scanned into. Without one
// the server took the secret on trust: a QR code scanned wrongly, or a secret mistyped, turned
// two-factor on against a key nobody holds, and the next sign-in locked the owner out of their
// own account. A code that matches proves the secret reached the device before it is relied on.

public sealed record EnableTwoFactorCommand(Guid ActorId, string Secret, string? Code = null) : ICommand<bool>;

public sealed record DisableTwoFactorCommand(Guid ActorId) : ICommand<bool>;

/// <summary>Administrator-only: lets a locked-out owner back in without waiting the delay out.</summary>
public sealed record UnlockUserCommand(Guid ActorId, Guid UserId) : ICommand<bool>;

public sealed class EnableTwoFactorHandler : ICommandHandler<EnableTwoFactorCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public EnableTwoFactorHandler(IUserRepository users, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(EnableTwoFactorCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        if (!Totp.IsValid(c.Secret, c.Code, _clock.UtcNow))
            return Result<bool>.Fail(new Error("user.totp_code",
                "The code does not match the secret; type the six digits the authenticator shows now, after scanning the code."));

        // Enrolling is done to your own account and to nobody else's: a second factor somebody
        // else set up is a second factor somebody else holds.
        var enabled = actor.Value.EnableTwoFactor(c.Secret);
        if (enabled.IsFailure) return Result<bool>.Fail(enabled.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class DisableTwoFactorHandler : ICommandHandler<DisableTwoFactorCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public DisableTwoFactorHandler(IUserRepository users, IUnitOfWork uow)
    {
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DisableTwoFactorCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var disabled = actor.Value.DisableTwoFactor();
        if (disabled.IsFailure) return Result<bool>.Fail(disabled.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class UnlockUserHandler : ICommandHandler<UnlockUserCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public UnlockUserHandler(IUserRepository users, IUnitOfWork uow)
    {
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UnlockUserCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var user = await _users.GetById(new UserId(c.UserId), ct);
        if (user is null || user.Status == UserStatus.Deleted)
            return Result<bool>.Fail(ApplicationErrors.UserNotFound);

        // Clearing the counter, not the stamp: an administrator lifting a lock is not a reason
        // to end the sessions of somebody who was locked out by a stranger's guessing.
        var cleared = user.ClearFailedSignIns();
        if (cleared.IsFailure) return Result<bool>.Fail(cleared.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
