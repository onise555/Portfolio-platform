using Folio.Domain.Common;

namespace Folio.Domain.Users;

public sealed class User : AggregateRoot<UserId>
{
#pragma warning disable CS8618 // EF Core materialization
    private User() { }
#pragma warning restore CS8618

    private User(UserId id, EmailAddress email, string displayName, UserRole role, DateTimeOffset registeredAt)
        : base(id)
    {
        Email = email;
        DisplayName = displayName;
        Role = role;
        RegisteredAt = registeredAt;
        Status = UserStatus.Active;
    }

    public EmailAddress Email { get; private set; }
    public string DisplayName { get; private set; }
    public UserRole Role { get; private set; }
    public UserStatus Status { get; private set; }
    public DateTimeOffset RegisteredAt { get; private set; }
    public string? SuspensionReason { get; private set; }
    public PasswordHash? PasswordHash { get; private set; }
    public DateTimeOffset? LastSignInAt { get; private set; }
    public string? PasswordResetDigest { get; private set; }
    public DateTimeOffset? PasswordResetExpiresAt { get; private set; }

    /// <summary>
    /// An account can only sign in once it has a credential and while it is active. Suspension
    /// therefore revokes access immediately, without deleting anything.
    /// </summary>
    public bool CanSignIn => PasswordHash is not null && Status == UserStatus.Active;

    public static Result<User> Register(EmailAddress email, string displayName, UserRole role, IDateTimeProvider clock)
    {
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > 80)
            return Result<User>.Fail(new Error("user.name", "Display name is required (max 80 chars)."));

        var user = new User(UserId.New(), email, displayName.Trim(), role, clock.UtcNow);
        user.Raise(new UserRegistered(user.Id, clock.UtcNow));
        return Result<User>.Ok(user);
    }

    public Result ChangeDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > 80)
            return Result.Fail(new Error("user.name", "Display name is required (max 80 chars)."));
        DisplayName = displayName.Trim();
        return Result.Ok();
    }

    public Result SetPassword(PasswordHash hash)
    {
        if (Status != UserStatus.Active)
            return Result.Fail(new Error("user.not_active", "A suspended account cannot set a password."));

        PasswordHash = hash;
        return Result.Ok();
    }

    /// <summary>
    /// Starts a reset. Issuing a new token invalidates any previous one, so a leaked link stops
    /// working the moment the real owner asks for another.
    /// </summary>
    public Result<PasswordResetToken> BeginPasswordReset(IDateTimeProvider clock, TimeSpan validFor)
    {
        if (Status != UserStatus.Active)
            return Result<PasswordResetToken>.Fail(
                new Error("user.not_active", "A suspended account cannot reset its password."));

        var token = PasswordResetToken.Generate();

        PasswordResetDigest = token.Digest;
        PasswordResetExpiresAt = clock.UtcNow.Add(validFor);

        Raise(new PasswordResetRequested(Id, Email.Value, token.Plaintext, PasswordResetExpiresAt.Value, clock.UtcNow));

        return Result<PasswordResetToken>.Ok(token);
    }

    /// <summary>
    /// Redeems a reset token. The token is cleared on success, so it can never be replayed —
    /// and the new password is applied in the same step, leaving no window in between.
    /// </summary>
    public Result CompletePasswordReset(string providedToken, PasswordHash newPassword, IDateTimeProvider clock)
    {
        if (PasswordResetDigest is null || PasswordResetExpiresAt is null)
            return Result.Fail(new Error("auth.reset_not_requested", "No password reset is pending."));

        if (PasswordResetExpiresAt.Value <= clock.UtcNow)
        {
            ClearPasswordReset();
            return Result.Fail(new Error("auth.reset_expired", "This reset link has expired."));
        }

        if (!PasswordResetToken.Matches(PasswordResetDigest, providedToken ?? string.Empty))
            return Result.Fail(new Error("auth.reset_invalid", "This reset link is not valid."));

        var applied = SetPassword(newPassword);
        if (applied.IsFailure) return applied;

        ClearPasswordReset();
        return Result.Ok();
    }

    private void ClearPasswordReset()
    {
        PasswordResetDigest = null;
        PasswordResetExpiresAt = null;
    }

    public Result RecordSignIn(IDateTimeProvider clock)
    {
        if (!CanSignIn)
            return Result.Fail(new Error("user.cannot_sign_in", "This account cannot sign in."));

        LastSignInAt = clock.UtcNow;
        return Result.Ok();
    }

    public Result ChangeRole(UserRole role)
    {
        Role = role;
        return Result.Ok();
    }

    public Result Suspend(string? reason)
    {
        if (Status != UserStatus.Active)
            return Result.Fail(new Error("user.not_active", "Only active users can be suspended."));
        Status = UserStatus.Suspended;
        SuspensionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        // A pending reset link would otherwise survive the suspension it was meant to stop.
        ClearPasswordReset();

        return Result.Ok();
    }

    public Result Reactivate()
    {
        if (Status != UserStatus.Suspended)
            return Result.Fail(new Error("user.not_suspended", "Only suspended users can be reactivated."));
        Status = UserStatus.Active;
        SuspensionReason = null;
        return Result.Ok();
    }
}
