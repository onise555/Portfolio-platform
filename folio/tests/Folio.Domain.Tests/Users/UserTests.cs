using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class UserTests
{
    public static void Run()
    {
        Check.Section("Users");

        var clock = new FixedClock();

        Check.Fails(User.Register(EmailAddress.Create("onise@example.com").Value, "  ", UserRole.Owner, clock),
            "user.name", "blank display name rejected");

        var user = User.Register(EmailAddress.Create("onise@example.com").Value, "Onise", UserRole.Owner, clock).Value;
        Check.True(user.Status == UserStatus.Active, "registered user is active");
        Check.True(user.DomainEvents.Any(e => e is UserRegistered), "registration raised UserRegistered");
        Check.Ok(user.Suspend("abuse report"), "active user suspended");
        Check.Fails(user.Suspend(null), "user.not_active", "double suspension rejected");
        Check.Ok(user.Reactivate(), "suspended user reactivated");
        Check.Fails(user.Reactivate(), "user.not_suspended", "double reactivation rejected");

        Check.Section("Account security");

        var clock2 = new FixedClock();
        var account = User.Register(EmailAddress.Create("locked@example.com").Value,
            "Locked", UserRole.Owner, clock2).Value;
        account.SetPassword(PasswordHash.FromHashed(new string('h', 60)).Value, clock2);

        var firstStamp = account.SecurityStamp;
        Check.True(firstStamp != Guid.Empty, "a new account carries a security stamp");

        // Sessions are not listed - the cookie is the session - so signing out everywhere is
        // the stamp turning, and every cookie that carries the old one is refused next time.
        Check.Ok(account.SignOutEverywhere(), "an account signs itself out everywhere");
        Check.True(account.SecurityStamp != firstStamp, "and its security stamp turned");
        firstStamp = account.SecurityStamp;

        // Nine wrong guesses are a person; the tenth is somebody trying.
        for (var i = 0; i < 9; i++) account.RecordFailedSignIn(clock2);
        Check.True(!account.IsLockedOut(clock2), "nine failures do not lock the account");

        account.RecordFailedSignIn(clock2);
        Check.True(account.IsLockedOut(clock2), "the tenth does");
        Check.Fails(account.RecordSignIn(clock2), "user.locked_out",
            "and the correct password is refused while it holds");

        // Locking ends whatever is already open: a guess that landed before the lock would
        // otherwise keep the session it earned.
        Check.True(account.SecurityStamp != firstStamp, "locking revokes existing sessions");

        var lockedUntil = account.LockedUntil!.Value;
        account.RecordFailedSignIn(clock2);
        Check.True(account.LockedUntil > lockedUntil,
            "each further attempt pushes the lock further out, doubling rather than adding");

        clock2.Advance(TimeSpan.FromDays(2));
        Check.True(!account.IsLockedOut(clock2), "the lock expires against the clock, with no job to run it");
        Check.Ok(account.RecordSignIn(clock2), "and the account signs in again");
        Check.True(account.FailedAttempts == 0,
            "a sign-in that worked is the only thing that forgives the ones that did not");

        var beforePassword = account.SecurityStamp;
        account.SetPassword(PasswordHash.FromHashed(new string('j', 60)).Value, clock2);
        Check.True(account.SecurityStamp != beforePassword,
            "changing a password ends every session, which is the point of changing it");

        Check.Fails(account.EnableTwoFactor("short", clock2), "user.totp_secret", "a short TOTP secret is refused");
        Check.Ok(account.EnableTwoFactor(new string('s', 32), clock2), "two-factor enrolled");
        Check.True(account.TwoFactorEnabled, "and the account reports it");
        Check.Fails(account.EnableTwoFactor(new string('t', 32), clock2), "user.totp_enrolled",
            "enrolling twice is refused rather than silently replacing the secret");
        Check.Ok(account.DisableTwoFactor(), "two-factor removed");
        Check.Fails(account.DisableTwoFactor(), "user.totp_absent", "removing it twice is refused");

        var beforeSuspension = account.SecurityStamp;
        account.Suspend("Testing");
        Check.True(account.SecurityStamp != beforeSuspension,
            "suspending ends open sessions: otherwise it suspends only whoever is not signed in");

        Check.Section("Users / recovery codes, the way back when the phone is gone");

        var guarded = User.Register(EmailAddress.Create("guarded@example.com").Value,
            "Guarded", UserRole.Owner, clock2).Value;
        Check.Fails(guarded.IssueRecoveryCodes(), "user.totp_absent",
            "there is nothing to recover without a second factor");
        guarded.EnableTwoFactor(new string('s', 32), clock2);

        var codes = guarded.IssueRecoveryCodes().Value;
        Check.True(codes.Count == RecoveryCodes.Count && codes.Distinct().Count() == codes.Count
                   && guarded.RecoveryCodesLeft == RecoveryCodes.Count,
            $"ten distinct codes, and the account counts ten left ({guarded.RecoveryCodesLeft})");
        Check.True(codes.All(c => c.Length == 11 && c[5] == '-' && !c.Any(ch => "01ilo".Contains(ch))),
            "written as xxxxx-xxxxx, with no character that reads as another");

        Check.True(!guarded.RedeemRecoveryCode("aaaaa-bbbbb"), "a code that was never issued opens nothing");
        Check.True(guarded.RedeemRecoveryCode("  " + codes[3].ToUpperInvariant().Replace('-', ' ') + " "),
            "an issued code is accepted however it is typed");
        Check.True(!guarded.RedeemRecoveryCode(codes[3]) && guarded.RecoveryCodesLeft == 9,
            "and only once");

        var replaced = guarded.IssueRecoveryCodes().Value;
        Check.True(!guarded.RedeemRecoveryCode(codes[0]) && guarded.RecoveryCodesLeft == 10,
            "a new set retires the old one entirely");
        guarded.DisableTwoFactor();
        Check.True(guarded.RecoveryCodesLeft == 0 && !guarded.RedeemRecoveryCode(replaced[0]),
            "and turning two-factor off takes the codes with it");

        Check.Section("Users / moving the account to another address");

        guarded.SetPassword(PasswordHash.FromHashed(new string('m', 60)).Value, clock2);
        guarded.BeginPasswordReset(clock2, TimeSpan.FromHours(1));
        var beforeMove = guarded.SecurityStamp;
        var link = guarded.RequestEmailChange(EmailAddress.Create("moved@example.com").Value, clock2, TimeSpan.FromDays(1)).Value;
        Check.True(guarded.Email.Value == "guarded@example.com" && guarded.SecurityStamp == beforeMove,
            "asking to move changes nothing yet: the account signs in where it was until the link is opened");
        Check.Ok(guarded.ConfirmEmail(link.Plaintext, clock2), "the address moves when the link is opened");
        Check.True(guarded.Email.Value == "moved@example.com" && guarded.PasswordResetDigest is null
                   && guarded.SecurityStamp != beforeMove,
            "a reset link sent to the old address dies with it, and every other session ends");
        var unmoved = guarded.SecurityStamp;
        Check.Fails(guarded.RequestEmailChange(EmailAddress.Create("moved@example.com").Value, clock2, TimeSpan.FromDays(1)),
            "user.email_confirmed", "moving to where it is, confirmed, is refused");
        Check.True(guarded.SecurityStamp == unmoved, "and ends nobody's session");

        Check.Section("Users / a reset lets a locked-out owner back in");

        var locked = User.Register(EmailAddress.Create("locked-out@example.com").Value,
            "Locked", UserRole.Administrator, clock2).Value;
        locked.SetPassword(PasswordHash.FromHashed(new string('p', 60)).Value, clock2);
        for (var i = 0; i < User.MaxFailedAttempts + 5; i++) locked.RecordFailedSignIn(clock2);
        Check.True(locked.IsLockedOut(clock2), "fifteen failures lock the account for a while");
        var resetToken = locked.BeginPasswordReset(clock2, TimeSpan.FromHours(1)).Value;
        Check.Ok(locked.CompletePasswordReset(resetToken.Plaintext, PasswordHash.FromHashed(new string('q', 60)).Value, clock2),
            "the owner resets the password from the link");
        Check.True(!locked.IsLockedOut(clock2) && locked.FailedAttempts == 0,
            "and the reset lifts the lock: proving the mailbox is a better answer than waiting a day");
        Check.Ok(locked.RecordSignIn(clock2), "so the next sign-in works at once");

        Check.Section("Users / erasure keeps the id and nothing else");

        var leaver = User.Register(EmailAddress.Create("leaver@example.com").Value,
            "Leaver", UserRole.Owner, clock2).Value;
        leaver.SetPassword(PasswordHash.FromHashed(new string('k', 60)).Value, clock2);
        leaver.EnableTwoFactor(new string('s', 32), clock2);
        leaver.AddPasskey(Passkey.Create([1, 2, 3], [4, 5], 0, Guid.NewGuid(), "Phone", clock2.UtcNow).Value);
        leaver.SetPreferences("Asia/Tbilisi", "ka", MediaId.New());
        leaver.BeginPasswordReset(clock2, TimeSpan.FromHours(1));
        leaver.Suspend("Asked to leave.");

        var leaverId = leaver.Id;
        var leaverStamp = leaver.SecurityStamp;

        Check.Ok(leaver.Erase(), "a suspended account can be erased");
        Check.True(leaver.Status == UserStatus.Deleted && leaver.Id == leaverId,
            "the status says so and the id is the one it had, so the history still resolves");
        Check.True(leaver.Email.Value.EndsWith("@deleted.invalid", StringComparison.Ordinal)
                   && leaver.Email.Value.Contains(leaverId.Value.ToString("N"), StringComparison.Ordinal),
            $"the address is gone, replaced by one nothing delivers to ({leaver.Email.Value})");
        Check.True(leaver.DisplayName == User.ErasedName && leaver.SuspensionReason is null,
            "and so is the name, along with the reason it was suspended");
        Check.True(leaver.PasswordHash is null && !leaver.TwoFactorEnabled && !leaver.HasPasskey,
            "every credential is gone: password, second factor and passkeys");
        Check.True(leaver.PasswordResetDigest is null && leaver.Avatar is null && leaver.TimeZone == "UTC",
            "and the pending reset, the avatar and the time zone with them");
        Check.True(!leaver.CanSignIn && leaver.SecurityStamp != leaverStamp,
            "it cannot sign in, and a session open when it went ends on its next request");
        Check.Fails(leaver.Erase(), "user.not_active", "erasing it twice is refused");
        Check.Fails(leaver.Reactivate(), "user.not_suspended", "and nothing brings it back");
    }
}
