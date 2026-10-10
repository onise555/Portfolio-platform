using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// "A change is confirmed from the new address": asking moves nothing, the link moves it, the old
/// address is told, and an address is confirmed only by something that reached it.
/// </summary>
public static class EmailConfirmationTests
{
    public static void Run()
    {
        Check.Section("Users / an address moves when the link sent there is opened");

        var clock = new FixedClock();
        var day = TimeSpan.FromDays(1);
        var user = User.Register(EmailAddress.Create("first@example.com").Value, "Mover", UserRole.Owner, clock).Value;
        user.SetPassword(PasswordHash.FromHashed(new string('h', 60)).Value, clock);
        user.ClearDomainEvents();

        Check.True(user.EmailConfirmedAt is null && user.PendingEmail is null,
            "a new account's address is not confirmed, and nothing is waiting");
        Check.Fails(user.ConfirmEmail("anything", clock), "user.email_confirmation_missing",
            "a link with nothing waiting for it is refused");

        var stamp = user.SecurityStamp;
        var token = user.RequestEmailChange(EmailAddress.Create("second@example.com").Value, clock, day).Value;
        var asked = user.DomainEvents.OfType<EmailConfirmationRequested>().SingleOrDefault();
        Check.True(asked is { Email: "second@example.com", Moving: true } && asked.Token == token.Plaintext
                   && user.PendingEmail?.Value == "second@example.com" && user.Email.Value == "first@example.com"
                   && user.SecurityStamp == stamp,
            "asking sends a link to the new address and moves nothing yet");
        Check.True(user.EmailConfirmationDigest is { Length: 64 } && user.EmailConfirmationDigest != token.Plaintext,
            "the link is kept as its digest, never as itself");

        var replaced = token;
        token = user.RequestEmailChange(EmailAddress.Create("third@example.com").Value, clock, day).Value;
        Check.Fails(user.ConfirmEmail(replaced.Plaintext, clock), "user.email_confirmation_invalid",
            "a second request replaces the first: only the last link sent works");
        Check.Fails(user.ConfirmEmail("not-the-token", clock), "user.email_confirmation_invalid", "nor does a made-up one");

        user.ClearDomainEvents();
        clock.Advance(TimeSpan.FromHours(3));
        Check.Ok(user.ConfirmEmail(token.Plaintext, clock), "the last link moves the account");
        var moved = user.DomainEvents.OfType<EmailChanged>().SingleOrDefault();
        Check.True(user.Email.Value == "third@example.com" && user.EmailConfirmedAt == clock.UtcNow
                   && user.PendingEmail is null && user.EmailConfirmationDigest is null && user.SecurityStamp != stamp,
            "to the address it was sent to, confirmed as of now, every other session ended");
        Check.True(moved is { OldEmail: "first@example.com", NewEmail: "third@example.com" },
            "and the old address is told where it went");
        Check.Fails(user.ConfirmEmail(token.Plaintext, clock), "user.email_confirmation_missing", "the link works once");

        Check.Section("Users / a link runs out, and can be taken back");

        var late = user.RequestEmailChange(EmailAddress.Create("fourth@example.com").Value, clock, day).Value;
        clock.Advance(day);
        Check.Fails(user.ConfirmEmail(late.Plaintext, clock), "user.email_confirmation_expired", "a link a day old has expired");
        Check.True(user.PendingEmail is null && user.Email.Value == "third@example.com",
            "and nothing waits any more: the next one is asked for fresh");

        var dropped = user.RequestEmailChange(EmailAddress.Create("fifth@example.com").Value, clock, day).Value;
        Check.Ok(user.CancelEmailChange(), "a waiting move is dropped");
        Check.Fails(user.ConfirmEmail(dropped.Plaintext, clock), "user.email_confirmation_missing", "and its link stops working");
        Check.Ok(user.CancelEmailChange(), "dropping what is not there is not an error");

        Check.Section("Users / an address is confirmed only by something that reached it");

        var invited = User.Register(EmailAddress.Create("invited@example.com").Value, "Invited", UserRole.Collaborator, clock).Value;
        invited.SetPassword(PasswordHash.FromHashed(new string('i', 60)).Value, clock);
        invited.ClearDomainEvents();
        var keep = invited.SecurityStamp;
        var own = invited.RequestEmailChange(invited.Email, clock, day).Value;
        Check.True(invited.DomainEvents.OfType<EmailConfirmationRequested>().Single() is { Moving: false, Email: "invited@example.com" },
            "an address can be confirmed where it is: the link goes to it");
        Check.Ok(invited.ConfirmEmail(own.Plaintext, clock), "and opening it");
        Check.True(invited.EmailConfirmedAt is not null && invited.SecurityStamp == keep
                   && !invited.DomainEvents.OfType<EmailChanged>().Any(),
            "confirms it without moving anything or ending a session");
        Check.Fails(invited.RequestEmailChange(invited.Email, clock, day), "user.email_confirmed",
            "and a confirmed address is not confirmed twice");

        var reset = User.Register(EmailAddress.Create("reset@example.com").Value, "Reset", UserRole.Owner, clock).Value;
        reset.SetPassword(PasswordHash.FromHashed(new string('r', 60)).Value, clock);
        var resetLink = reset.BeginPasswordReset(clock, TimeSpan.FromHours(1)).Value;
        Check.Ok(reset.CompletePasswordReset(resetLink.Plaintext, PasswordHash.FromHashed(new string('s', 60)).Value, clock),
            "a password reset is completed");
        Check.True(reset.EmailConfirmedAt == clock.UtcNow, "and its link reached the address, so the address is confirmed");

        Check.Section("Users / a suspended account moves nowhere");

        var held = User.Register(EmailAddress.Create("held@example.com").Value, "Held", UserRole.Owner, clock).Value;
        held.SetPassword(PasswordHash.FromHashed(new string('x', 60)).Value, clock);
        var waiting = held.RequestEmailChange(EmailAddress.Create("elsewhere@example.com").Value, clock, day).Value;
        held.Suspend("review");
        Check.True(held.PendingEmail is null, "suspending drops the move that was waiting, as it drops a reset link");
        Check.Fails(held.ConfirmEmail(waiting.Plaintext, clock), "user.email_confirmation_missing", "so its link opens nothing");
        Check.Fails(held.RequestEmailChange(EmailAddress.Create("elsewhere@example.com").Value, clock, day), "user.not_active",
            "and a suspended account cannot ask again");
    }
}
