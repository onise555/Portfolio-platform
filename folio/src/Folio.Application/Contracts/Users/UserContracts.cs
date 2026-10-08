namespace Folio.Application.Contracts;

public sealed record UserDto(
    Guid Id, string Email, string DisplayName, string Role, string Status,
    DateTimeOffset RegisteredAt, string? SuspensionReason,
    // Recorded on every sign-in and read by nothing, so the one question an administrator
    // actually asks of a user list - is this account still in use? - had no answer.
    DateTimeOffset? LastSignInAt = null,
    // Until when sign-in is refused after repeated failures; null or past means not locked. The
    // administrator's Unlock button had nothing telling it which account needed it.
    DateTimeOffset? LockedUntil = null);

/// <summary>
/// The signed-in user's own account: who they are, whether a second factor guards it, and the
/// preferences they set - time zone, the language they are written to in, their avatar. Each of
/// these could be written and none read back.
/// </summary>
public sealed record AccountDto(
    Guid Id, string Email, string DisplayName, string Role, string Status,
    bool TwoFactorEnabled, bool HasPassword, string TimeZone, string Locale, Guid? AvatarId,
    DateTimeOffset RegisteredAt, DateTimeOffset? LastSignInAt,
    // How many recovery codes are unused, so the account screen can say when to make more. Zero
    // with two-factor on means the owner has no way back if the authenticator goes.
    int RecoveryCodesLeft = 0);
