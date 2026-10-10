using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Auth;

public sealed record SetPasswordCommand(
    Guid ActorId, Guid UserId, string NewPassword, string? CurrentPassword = null) : ICommand<bool>;

/// <summary>
/// Two distinct paths, because they defend against different things.
///
/// <para>Changing your own password requires the current one. Without that check, a session
/// picked up from an unlocked laptop is enough to change the password and lock the real owner
/// out — the session becomes permanent ownership.</para>
///
/// <para>An owner resetting someone else's password cannot know it, so the check there is being
/// an active owner. That is also the recovery path when a password is genuinely forgotten.</para>
///
/// <para>The length floor is deliberately high and the composition rules deliberately absent:
/// length beats symbol classes, and this is a single-owner site, not a consumer product.</para>
/// </summary>
public sealed class SetPasswordHandler : ICommandHandler<SetPasswordCommand, bool>
{
    public const int MinimumLength = 12;

    private static readonly Error CurrentPasswordRequired =
        new("auth.current_password_required", "The current password is required to change your own.");

    private readonly IUserRepository _users;
    private readonly IPasswordHasher _hasher;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public SetPasswordHandler(IUserRepository users, IPasswordHasher hasher, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _hasher = hasher;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(SetPasswordCommand c, CancellationToken ct)
    {
        var self = c.ActorId == c.UserId;

        if (!self)
        {
            var owner = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
            if (owner.IsFailure) return Result<bool>.Fail(owner.Error);
        }

        if (string.IsNullOrWhiteSpace(c.NewPassword) || c.NewPassword.Length < MinimumLength)
            return Result<bool>.Fail(new Error("user.password_weak",
                $"A password must be at least {MinimumLength} characters."));

        var user = await _users.GetById(new UserId(c.UserId), ct);
        if (user is null) return Result<bool>.Fail(ApplicationErrors.UserNotFound);

        if (self && user.PasswordHash is not null)
        {
            if (string.IsNullOrEmpty(c.CurrentPassword))
                return Result<bool>.Fail(CurrentPasswordRequired);

            if (_hasher.Verify(user.PasswordHash.Value, c.CurrentPassword) == PasswordVerification.Failed)
                return Result<bool>.Fail(CurrentPasswordRequired);
        }

        var hash = PasswordHash.FromHashed(_hasher.Hash(c.NewPassword));
        if (hash.IsFailure) return Result<bool>.Fail(hash.Error);

        var applied = user.SetPassword(hash.Value, _clock);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
