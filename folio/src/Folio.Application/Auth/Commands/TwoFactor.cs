using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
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

public sealed record EnableTwoFactorCommand(Guid ActorId, string Secret, string? Code = null)
    : ICommand<RecoveryCodesDto>;

/// <summary>
/// Turning the second factor off has to be confirmed by something only the owner holds: the
/// password, or a code from the authenticator (a recovery code counts). A session alone is not
/// enough - a session is exactly what somebody at an unlocked laptop has, and switching off the
/// factor that protects against them should not be the first thing they can do with it.
/// </summary>
public sealed record DisableTwoFactorCommand(Guid ActorId, string? Password = null, string? Code = null)
    : ICommand<bool>;

/// <summary>A fresh set of recovery codes, confirmed the way switching two-factor off is.</summary>
public sealed record RegenerateRecoveryCodesCommand(Guid ActorId, string? Password = null, string? Code = null)
    : ICommand<RecoveryCodesDto>;

/// <summary>Administrator-only: lets a locked-out owner back in without waiting the delay out.</summary>
public sealed record UnlockUserCommand(Guid ActorId, Guid UserId) : ICommand<bool>;

/// <summary>
/// "Prove it is still you" for the two-factor settings: the current password, or a current code
/// from the authenticator, or one of the recovery codes.
///
/// <para>A wrong answer counts as a failed sign-in. Six digits is a million guesses, and without
/// the count a borrowed session could walk through them here instead of at the login form, where
/// they are counted; with it, ten wrong answers lock the account and rotate the stamp, which ends
/// the borrowed session too.</para>
/// </summary>
internal static class TwoFactorConfirmation
{
    public static readonly Error Required = new("auth.confirmation_required",
        "Confirm with your current password, or a code from your authenticator or your recovery sheet.");

    public static async Task<Result> Confirm(
        User user, string? password, string? code, IPasswordHasher hasher, IUnitOfWork uow,
        IDateTimeProvider clock, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(password) && string.IsNullOrWhiteSpace(code))
            return Result.Fail(Required);

        var byPassword = !string.IsNullOrEmpty(password) && user.PasswordHash is not null
                         && hasher.Verify(user.PasswordHash.Value, password) != PasswordVerification.Failed;

        var byCode = !byPassword && !string.IsNullOrWhiteSpace(code)
                     && (Totp.IsValid(user.TotpSecret, code, clock.UtcNow) || user.RedeemRecoveryCode(code));

        if (byPassword || byCode) return Result.Ok();

        user.RecordFailedSignIn(clock);
        await uow.SaveChangesAsync(ct);
        return Result.Fail(Required);
    }
}

public sealed class EnableTwoFactorHandler : ICommandHandler<EnableTwoFactorCommand, RecoveryCodesDto>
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

    public async Task<Result<RecoveryCodesDto>> Handle(EnableTwoFactorCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<RecoveryCodesDto>.Fail(actor.Error);

        if (!Totp.IsValid(c.Secret, c.Code, _clock.UtcNow))
            return Result<RecoveryCodesDto>.Fail(new Error("user.totp_code",
                "The code does not match the secret; type the six digits the authenticator shows now, after scanning the code."));

        // Enrolling is done to your own account and to nobody else's: a second factor somebody
        // else set up is a second factor somebody else holds.
        var enabled = actor.Value.EnableTwoFactor(c.Secret, _clock);
        if (enabled.IsFailure) return Result<RecoveryCodesDto>.Fail(enabled.Error);

        // Issued in the same step, because this is the one moment the owner is certainly looking
        // at the screen: a second factor switched on with no way back is a lockout waiting for a
        // lost phone, on an instance whose only administrator is the person locked out.
        var codes = actor.Value.IssueRecoveryCodes();
        if (codes.IsFailure) return Result<RecoveryCodesDto>.Fail(codes.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<RecoveryCodesDto>.Ok(new RecoveryCodesDto(codes.Value));
    }
}

public sealed class DisableTwoFactorHandler : ICommandHandler<DisableTwoFactorCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IPasswordHasher _hasher;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public DisableTwoFactorHandler(
        IUserRepository users, IPasswordHasher hasher, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _hasher = hasher;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(DisableTwoFactorCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        // Absent is answered before the confirmation is asked for, so an owner with nothing to
        // switch off is told so rather than asked for a code from an authenticator they lack.
        if (!actor.Value.TwoFactorEnabled)
            return Result<bool>.Fail(new Error("user.totp_absent", "Two-factor authentication is not enabled."));

        var confirmed = await TwoFactorConfirmation.Confirm(
            actor.Value, c.Password, c.Code, _hasher, _uow, _clock, ct);
        if (confirmed.IsFailure) return Result<bool>.Fail(confirmed.Error);

        var disabled = actor.Value.DisableTwoFactor();
        if (disabled.IsFailure) return Result<bool>.Fail(disabled.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>
/// Replaces the recovery codes: for the owner who used some, lost the sheet, or enrolled before
/// codes existed. The old set stops working the moment the new one is issued.
/// </summary>
public sealed class RegenerateRecoveryCodesHandler
    : ICommandHandler<RegenerateRecoveryCodesCommand, RecoveryCodesDto>
{
    private readonly IUserRepository _users;
    private readonly IPasswordHasher _hasher;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public RegenerateRecoveryCodesHandler(
        IUserRepository users, IPasswordHasher hasher, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _hasher = hasher;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<RecoveryCodesDto>> Handle(RegenerateRecoveryCodesCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<RecoveryCodesDto>.Fail(actor.Error);

        if (!actor.Value.TwoFactorEnabled)
            return Result<RecoveryCodesDto>.Fail(
                new Error("user.totp_absent", "Two-factor authentication is not enabled."));

        var confirmed = await TwoFactorConfirmation.Confirm(
            actor.Value, c.Password, c.Code, _hasher, _uow, _clock, ct);
        if (confirmed.IsFailure) return Result<RecoveryCodesDto>.Fail(confirmed.Error);

        var codes = actor.Value.IssueRecoveryCodes();
        if (codes.IsFailure) return Result<RecoveryCodesDto>.Fail(codes.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<RecoveryCodesDto>.Ok(new RecoveryCodesDto(codes.Value));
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
