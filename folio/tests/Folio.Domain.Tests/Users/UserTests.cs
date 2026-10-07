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
        account.SetPassword(PasswordHash.FromHashed(new string('h', 60)).Value);

        var firstStamp = account.SecurityStamp;
        Check.True(firstStamp != Guid.Empty, "a new account carries a security stamp");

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
        account.SetPassword(PasswordHash.FromHashed(new string('j', 60)).Value);
        Check.True(account.SecurityStamp != beforePassword,
            "changing a password ends every session, which is the point of changing it");

        Check.Fails(account.EnableTwoFactor("short"), "user.totp_secret", "a short TOTP secret is refused");
        Check.Ok(account.EnableTwoFactor(new string('s', 32)), "two-factor enrolled");
        Check.True(account.TwoFactorEnabled, "and the account reports it");
        Check.Fails(account.EnableTwoFactor(new string('t', 32)), "user.totp_enrolled",
            "enrolling twice is refused rather than silently replacing the secret");
        Check.Ok(account.DisableTwoFactor(), "two-factor removed");
        Check.Fails(account.DisableTwoFactor(), "user.totp_absent", "removing it twice is refused");

        var beforeSuspension = account.SecurityStamp;
        account.Suspend("Testing");
        Check.True(account.SecurityStamp != beforeSuspension,
            "suspending ends open sessions: otherwise it suspends only whoever is not signed in");

        Check.Section("Users / erasure keeps the id and nothing else");

        var leaver = User.Register(EmailAddress.Create("leaver@example.com").Value,
            "Leaver", UserRole.Owner, clock2).Value;
        leaver.SetPassword(PasswordHash.FromHashed(new string('k', 60)).Value);
        leaver.EnableTwoFactor(new string('s', 32));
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
