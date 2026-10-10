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

    /// <summary>
    /// When the password was last set by somebody - the account's holder, a reset link, an
    /// administrator. Null for a password set before this was recorded. A hash upgraded in place
    /// at sign-in is the same password and does not move it.
    /// </summary>
    public DateTimeOffset? PasswordChangedAt { get; private set; }

    public string? PasswordResetDigest { get; private set; }
    public DateTimeOffset? PasswordResetExpiresAt { get; private set; }

    /// <summary>
    /// When the account's current address was last proven to receive mail - a confirmation link
    /// sent to it was opened, or a password reset sent to it was completed. Null until then: the
    /// address was typed by somebody and nothing has answered at it yet.
    /// </summary>
    public DateTimeOffset? EmailConfirmedAt { get; private set; }

    /// <summary>
    /// The address the account is moving to, waiting for the link sent there to be opened. The
    /// account signs in with <see cref="Email"/> until it is; null when nothing is waiting.
    /// </summary>
    public EmailAddress? PendingEmail { get; private set; }

    /// <summary>The digest of the link sent to <see cref="PendingEmail"/> (or to the current address, to confirm it).</summary>
    public string? EmailConfirmationDigest { get; private set; }
    public DateTimeOffset? EmailConfirmationExpiresAt { get; private set; }

    /// <summary>
    /// The shared secret behind a time-based one-time code, when the owner has enrolled. Null
    /// means password only, which is where every account starts.
    ///
    /// <para>TOTP rather than passkeys in v1: passkeys are the better credential and the
    /// specification asked for them first, but Fido2.NET is an additional dependency on .NET 8,
    /// and TOTP closes most of the gap with none. ADR-13 records that as a decision rather than
    /// leaving it as a gap somebody finds later.</para>
    /// </summary>
    public const int MaxPasskeys = 10;

    private readonly List<Passkey> _passkeys = new();

    /// <summary>
    /// The owner's own time zone. Quiet hours are a statement about somebody's night, and a
    /// notification judged in UTC silences the wrong nine hours for most of the world.
    /// </summary>
    public string TimeZone { get; private set; } = "UTC";

    /// <summary>Which language to write to them in. Separate from the site's content language:
    /// the portfolio can be English while its owner reads Georgian.</summary>
    public string Locale { get; private set; } = "en";

    /// <summary>Distinct from the portfolio's profile avatar - this is the person operating the
    /// admin, and one account may run more than one portfolio.</summary>
    public MediaId? Avatar { get; private set; }

    public string? TotpSecret { get; private set; }

    public bool TwoFactorEnabled => TotpSecret is not null;

    /// <summary>When the authenticator app was paired; null while two-factor is off.</summary>
    public DateTimeOffset? TwoFactorEnabledAt { get; private set; }

    /// <summary>How many sign-ins have failed since the last one that worked.</summary>
    public int FailedAttempts { get; private set; }

    /// <summary>When the account stops refusing. Null means it is not locked.</summary>
    public DateTimeOffset? LockedUntil { get; private set; }

    /// <summary>
    /// Changes whenever every existing session must stop working: a password change, a lock, a
    /// suspension. The cookie carries it, so a stolen cookie dies the moment the owner reacts -
    /// without this, changing a password locks nobody out but the person who changed it.
    /// </summary>
    public Guid SecurityStamp { get; private set; }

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

    public const int MaxFailedAttempts = 10;

    /// <summary>
    /// Whether the account is refusing sign-ins right now. Compared against the clock rather than
    /// cleared by a job: a lock that needed a background task to expire would outlive its reason
    /// every time the task was not running.
    /// </summary>
    public bool IsLockedOut(IDateTimeProvider clock) => LockedUntil is { } until && until > clock.UtcNow;

    /// <summary>
    /// Records a failed sign-in and locks the account once they add up.
    ///
    /// <para>The delay doubles: two minutes, then four, then eight, to a ceiling of a day. Linear
    /// backoff is a rate limit, which an attacker with time simply waits out; doubling makes the
    /// eleventh guess cost minutes and the twentieth cost hours, while a person who mistyped
    /// twice never notices it exists.</para>
    /// </summary>
    public Result RecordFailedSignIn(IDateTimeProvider clock)
    {
        FailedAttempts++;

        if (FailedAttempts < MaxFailedAttempts) return Result.Ok();

        var overshoot = Math.Min(FailedAttempts - MaxFailedAttempts, 9);
        var delay = TimeSpan.FromMinutes(2 * Math.Pow(2, overshoot));

        LockedUntil = clock.UtcNow.Add(delay > TimeSpan.FromDays(1) ? TimeSpan.FromDays(1) : delay);

        // Locking revokes what is already open. An attacker who guessed once before being locked
        // out would otherwise keep the session that guess earned them.
        SecurityStamp = Guid.NewGuid();
        return Result.Ok();
    }

    /// <summary>Clears the counter after a sign-in that worked. Nothing else clears it.</summary>
    public Result ClearFailedSignIns()
    {
        FailedAttempts = 0;
        LockedUntil = null;
        return Result.Ok();
    }

    /// <summary>
    /// Enrols a second factor. The secret is generated outside the domain, because generating it
    /// needs a cryptographic random source and a domain that reached for one would be reaching
    /// past its own boundary.
    /// </summary>
    /// <summary>
    /// Registered authenticators. SPEC 7.2 puts these first, ahead of TOTP and well ahead of the
    /// password: a passkey cannot be phished, because the signature is bound to the origin that
    /// asked for it and the private key never leaves the device.
    /// </summary>
    public IReadOnlyList<Passkey> Passkeys => _passkeys;

    public bool HasPasskey => _passkeys.Count > 0;

    public Result AddPasskey(Passkey passkey)
    {
        if (Status != UserStatus.Active)
            return Result.Fail(new Error("user.inactive", "Only an active account can register a passkey."));

        if (_passkeys.Count >= MaxPasskeys)
            return Result.Fail(new Error("passkey.limit", $"At most {MaxPasskeys} passkeys."));

        // Registering the same authenticator twice would leave two rows with independent sign
        // counters, and the stale one would then look like a clone of the fresh one.
        if (_passkeys.Any(p => p.CredentialId.SequenceEqual(passkey.CredentialId)))
            return Result.Fail(new Error("passkey.duplicate", "That authenticator is already registered."));

        _passkeys.Add(passkey);
        return Result.Ok();
    }

    public Result RemovePasskey(byte[] credentialId)
    {
        var removed = _passkeys.RemoveAll(p => p.CredentialId.SequenceEqual(credentialId));

        if (removed == 0)
            return Result.Fail(new Error("passkey.not_found", "No such passkey is registered."));

        // The security stamp changes, so any session that was riding on the removed authenticator
        // stops being valid. Removing a lost device has to actually log that device out.
        SecurityStamp = Guid.NewGuid();
        return Result.Ok();
    }

    public Passkey? FindPasskey(byte[] credentialId) =>
        _passkeys.FirstOrDefault(p => p.CredentialId.SequenceEqual(credentialId));

    /// <summary>
    /// Renames one of this account's authenticators. The security stamp is left alone: a new
    /// name changes what the list says, not what the device can do, and ending every session
    /// over a label would sign the owner out for tidying up.
    ///
    /// <para>The renamed passkey replaces the old one in the list rather than being edited where
    /// it stands. The list is stored as one JSON column whose change check compares the items, and
    /// an item edited in place compares equal to itself - the rename would read back as the old
    /// name on the next request, with nothing anywhere having failed.</para>
    /// </summary>
    public Result RenamePasskey(byte[] credentialId, string? name)
    {
        var index = _passkeys.FindIndex(p => p.CredentialId.SequenceEqual(credentialId));

        if (index < 0)
            return Result.Fail(new Error("passkey.not_found", "No such passkey is registered."));

        var renamed = _passkeys[index] with { };
        var applied = renamed.Rename(name);
        if (applied.IsFailure) return applied;

        _passkeys[index] = renamed;
        return Result.Ok();
    }

    /// <summary>
    /// Preferences, set together because they are edited together on one screen and are all
    /// about how this person is addressed rather than what they may do.
    /// </summary>
    public Result SetPreferences(string? timeZone, string? locale, MediaId? avatar)
    {
        if (string.IsNullOrWhiteSpace(timeZone) || timeZone.Trim().Length > 60)
            return Result.Fail(new Error("user.time_zone", "A time zone is required (max 60 chars)."));

        // Two letters, optionally with a region: "ka", "en-GB". Validated because an unknown
        // locale renders as its own raw string somewhere a person will read it.
        var code = (locale ?? "en").Trim();

        if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[a-z]{2}(-[A-Za-z]{2,4})?$"))
            return Result.Fail(new Error("user.locale", "A locale looks like \"ka\" or \"en-GB\"."));

        TimeZone = timeZone.Trim();
        Locale = code;
        Avatar = avatar;
        return Result.Ok();
    }

    public Result EnableTwoFactor(string secret, IDateTimeProvider clock)
    {
        if (string.IsNullOrWhiteSpace(secret) || secret.Trim().Length is < 16 or > 128)
            return Result.Fail(new Error("user.totp_secret",
                "A TOTP secret is between 16 and 128 characters."));
        if (TotpSecret is not null)
            return Result.Fail(new Error("user.totp_enrolled",
                "Two-factor authentication is already enabled; disable it before enrolling again."));

        TotpSecret = secret.Trim();
        TwoFactorEnabledAt = clock.UtcNow;
        SecurityStamp = Guid.NewGuid();
        return Result.Ok();
    }

    public Result DisableTwoFactor()
    {
        if (TotpSecret is null)
            return Result.Fail(new Error("user.totp_absent", "Two-factor authentication is not enabled."));

        TotpSecret = null;
        TwoFactorEnabledAt = null;

        // The codes are a way round the second factor, so with no second factor they are a way
        // round nothing - and kept, they would come back to life on the next enrolment.
        _recoveryCodes = null;
        SecurityStamp = Guid.NewGuid();
        return Result.Ok();
    }

    /// <summary>
    /// The digests of the recovery codes still unused, space separated. A field rather than a
    /// property: nothing outside this type has any business with them, not even to read the
    /// digests, and only the count is shown.
    /// </summary>
    private string? _recoveryCodes;

    /// <summary>How many recovery codes are left, so the account screen can say when to make more.</summary>
    public int RecoveryCodesLeft => string.IsNullOrEmpty(_recoveryCodes)
        ? 0
        : _recoveryCodes.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>
    /// A fresh set of recovery codes, replacing any left from before. Returned in the clear this
    /// once and stored only as digests, so a set nobody wrote down is a set nobody can use - and
    /// asking for a new one is how an owner who lost the sheet gets back to ten.
    /// </summary>
    public Result<IReadOnlyList<string>> IssueRecoveryCodes()
    {
        if (TotpSecret is null)
            return Result<IReadOnlyList<string>>.Fail(
                new Error("user.totp_absent", "Two-factor authentication is not enabled."));

        var codes = RecoveryCodes.Generate();
        _recoveryCodes = string.Join(' ', codes.Select(RecoveryCodes.DigestOf));
        return Result<IReadOnlyList<string>>.Ok(codes);
    }

    /// <summary>
    /// Spends one recovery code in place of an authenticator code. True and the code is gone, or
    /// false and nothing changed. Compared in fixed time against every stored digest, so how long
    /// a wrong guess takes says nothing about how close it was.
    /// </summary>
    public bool RedeemRecoveryCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrEmpty(_recoveryCodes)) return false;

        var offered = System.Text.Encoding.UTF8.GetBytes(RecoveryCodes.DigestOf(code));
        var stored = _recoveryCodes.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

        var match = -1;
        for (var i = 0; i < stored.Count; i++)
        {
            if (System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    offered, System.Text.Encoding.UTF8.GetBytes(stored[i])))
                match = i;
        }

        if (match < 0) return false;

        stored.RemoveAt(match);
        _recoveryCodes = stored.Count == 0 ? null : string.Join(' ', stored);
        return true;
    }

    /// <summary>
    /// Asks for the account to move to <paramref name="email"/>, or - when it is the address the
    /// account already has - for that address to be confirmed. A link is sent there, and nothing
    /// changes until it is opened (<see cref="ConfirmEmail"/>).
    ///
    /// <para>The caller proves it is the owner first - the password, checked by the use case -
    /// because the address is where a reset link goes, and whoever controls it controls the
    /// account. The link then proves the new address is real and theirs: a typo used to move the
    /// account to a mailbox nobody reads, and the next reset link went there.</para>
    ///
    /// <para>A new request replaces the one before it, so only the last link sent works.</para>
    /// </summary>
    public Result<PasswordResetToken> RequestEmailChange(EmailAddress email, IDateTimeProvider clock, TimeSpan validFor)
    {
        if (Status != UserStatus.Active)
            return Result<PasswordResetToken>.Fail(new Error("user.not_active", "Only an active account can change its address."));

        if (email == Email && EmailConfirmedAt is not null)
            return Result<PasswordResetToken>.Fail(new Error("user.email_confirmed",
                "That is already this account's address, and it is confirmed."));

        // The same random single-use token a reset link carries, kept as its digest.
        var token = PasswordResetToken.Generate();

        PendingEmail = email;
        EmailConfirmationDigest = token.Digest;
        EmailConfirmationExpiresAt = clock.UtcNow.Add(validFor);

        Raise(new EmailConfirmationRequested(
            Id, email.Value, token.Plaintext, EmailConfirmationExpiresAt.Value, Moving: email != Email, clock.UtcNow));

        return Result<PasswordResetToken>.Ok(token);
    }

    /// <summary>
    /// The link was opened. A move takes effect - every other session ends, a pending reset link to
    /// the old address dies, and the old address is told - and either way the address the account
    /// now has is confirmed.
    /// </summary>
    public Result ConfirmEmail(string? providedToken, IDateTimeProvider clock)
    {
        if (EmailConfirmationDigest is null || EmailConfirmationExpiresAt is null || PendingEmail is null)
            return Result.Fail(new Error("user.email_confirmation_missing", "No address is waiting to be confirmed."));

        if (EmailConfirmationExpiresAt.Value <= clock.UtcNow)
        {
            CancelEmailChange();
            return Result.Fail(new Error("user.email_confirmation_expired", "This confirmation link has expired."));
        }

        if (!PasswordResetToken.Matches(EmailConfirmationDigest, providedToken ?? string.Empty))
            return Result.Fail(new Error("user.email_confirmation_invalid", "This confirmation link is not valid."));

        if (Status != UserStatus.Active)
            return Result.Fail(new Error("user.not_active", "Only an active account can change its address."));

        var target = PendingEmail;
        CancelEmailChange();

        if (target != Email)
        {
            var old = Email;
            Email = target;
            ClearPasswordReset();
            SecurityStamp = Guid.NewGuid();
            Raise(new EmailChanged(Id, old.Value, target.Value, clock.UtcNow));
        }

        EmailConfirmedAt = clock.UtcNow;
        return Result.Ok();
    }

    /// <summary>Drops a move that is waiting; the link already sent stops working. Not an error when nothing waits.</summary>
    public Result CancelEmailChange()
    {
        PendingEmail = null;
        EmailConfirmationDigest = null;
        EmailConfirmationExpiresAt = null;
        return Result.Ok();
    }

    public Result SetPassword(PasswordHash hash, IDateTimeProvider clock)
    {
        if (Status != UserStatus.Active)
            return Result.Fail(new Error("user.not_active", "A suspended account cannot set a password."));

        PasswordHash = hash;
        PasswordChangedAt = clock.UtcNow;

        // Every existing session dies with the old password. Without this, changing a password
        // after a leak locks out nobody except the person who changed it.
        SecurityStamp = Guid.NewGuid();
        ClearFailedSignIns();
        return Result.Ok();
    }

    /// <summary>
    /// The same password, stored under a stronger hash. Sign-in calls this when the hasher says
    /// the stored form is out of date, and it is deliberately not <see cref="SetPassword"/>: that
    /// turns the security stamp, and an algorithm upgrade used to sign every other device out the
    /// first time the account signed in after a deploy - for a change the owner never made.
    /// </summary>
    public Result UpgradePasswordHash(PasswordHash hash)
    {
        // Only ever called with the password that was just verified against the stored hash, so
        // there is always one to replace; the status is not checked because sign-in already did.
        PasswordHash = hash;
        return Result.Ok();
    }

    /// <summary>
    /// Every session this account holds, ended at once - the phone left in a taxi, the laptop
    /// still signed in at a conference. One session can be ended on its own
    /// (<see cref="SignInSession.End"/>); this turns the stamp, and every session issued under
    /// the old one is over on its next request, this one included.
    /// </summary>
    public Result SignOutEverywhere()
    {
        SecurityStamp = Guid.NewGuid();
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

        var applied = SetPassword(newPassword, clock);
        if (applied.IsFailure) return applied;

        // The link reached this address and was opened from it: the address answers.
        EmailConfirmedAt = clock.UtcNow;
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
        if (IsLockedOut(clock))
            return Result.Fail(new Error("user.locked_out",
                "Too many failed attempts; this account is temporarily locked."));

        if (!CanSignIn)
            return Result.Fail(new Error("user.cannot_sign_in", "This account cannot sign in."));

        LastSignInAt = clock.UtcNow;

        // A sign-in that worked is the only thing that forgives the ones that did not.
        ClearFailedSignIns();
        return Result.Ok();
    }

    public Result ChangeRole(UserRole role)
    {
        Role = role;
        return Result.Ok();
    }

    /// <summary>
    /// Suspends the account and ends every session it has open. A suspension that left a live
    /// cookie working would suspend the account only for whoever is not already signed in.
    /// </summary>
    public Result Suspend(string? reason)
    {
        if (Status != UserStatus.Active)
            return Result.Fail(new Error("user.not_active", "Only active users can be suspended."));
        Status = UserStatus.Suspended;
        SuspensionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        SecurityStamp = Guid.NewGuid();

        // A pending reset link would otherwise survive the suspension it was meant to stop, and so
        // would a pending move of the address.
        ClearPasswordReset();
        CancelEmailChange();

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

    /// <summary>What an erased account is called wherever its id still appears.</summary>
    public const string ErasedName = "Deleted user";

    /// <summary>
    /// Deletes the person and keeps the id.
    ///
    /// <para>The row cannot go. The audit trail names its actor by this id, every revision names
    /// its author by it, and a removed row would leave all of them pointing at nothing - which
    /// is the reason suspension was the only way out until now. What can go is everything that
    /// is about the person rather than about the history: the address, the name, every
    /// credential, the preferences, a pending reset. What is left says that somebody who was
    /// here is not any more, and nothing about who.</para>
    ///
    /// <para>The address becomes one under <c>.invalid</c>, a top-level domain reserved so that
    /// nothing is ever delivered to it, carrying the id so the unique index still holds. The real
    /// address is then free, so the same person can be invited back as a new account.</para>
    ///
    /// <para>Signing in is refused three times over: no password, no passkey, and a status
    /// <see cref="CanSignIn"/> refuses on its own. The stamp rotates, so a session that was open
    /// when the account went ends on its next request.</para>
    /// </summary>
    public Result Erase()
    {
        if (Status == UserStatus.Deleted)
            return Result.Fail(new Error("user.not_active", "This account has already been deleted."));

        var placeholder = EmailAddress.Create(string.Create(
            System.Globalization.CultureInfo.InvariantCulture, $"deleted-{Id.Value:N}@deleted.invalid"));
        if (placeholder.IsFailure) return Result.Fail(placeholder.Error);

        Status = UserStatus.Deleted;
        Email = placeholder.Value;
        DisplayName = ErasedName;
        SuspensionReason = null;
        PasswordHash = null;
        TotpSecret = null;
        TwoFactorEnabledAt = null;
        PasswordChangedAt = null;
        EmailConfirmedAt = null;
        CancelEmailChange();
        _recoveryCodes = null;
        _passkeys.Clear();
        ClearPasswordReset();
        ClearFailedSignIns();
        TimeZone = "UTC";
        Locale = "en";
        Avatar = null;
        SecurityStamp = Guid.NewGuid();
        return Result.Ok();
    }
}
