using Folio.Application.Users;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// Moving your own account to another address, as the account screen does it: the password asks,
/// a link answers, and the account moves only then.
/// </summary>
public static class EmailConfirmationUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();

        var me = Some.User().WithEmail("mover@example.com").Named("Mover").Build();
        me.SetPassword(PasswordHash.FromHashed(w.Hasher.Hash("mover-password-long")).Value, w.Clock);
        var other = Some.User().WithEmail("taken@example.com").Build();
        foreach (var u in new[] { me, other }) w.Users.Items[u.Id] = u;

        var change = new ChangeMyEmailHandler(w.Users, w.Hasher, w.Uow, w.Clock);
        var confirm = new ConfirmEmailHandler(w.Users, w.Uow, w.Clock);
        var cancel = new CancelEmailChangeHandler(w.Users, w.Uow);
        var own = new ConfirmMyEmailHandler(w.Users, w.Uow, w.Clock);

        string LatestLink(User u) => u.DomainEvents.OfType<EmailConfirmationRequested>().Last().Token;

        Check.Section("Email / asking to move needs the password, and moves nothing");

        Check.Fails(await change.Handle(new ChangeMyEmailCommand(me.Id.Value, "moved@example.com", "wrong-password"), default),
            "auth.current_password_required", "a wrong password is refused");
        Check.True(me.FailedAttempts == 1, "and counted, as a wrong sign-in is");
        Check.Fails(await change.Handle(new ChangeMyEmailCommand(me.Id.Value, "mover@example.com", "mover-password-long"), default),
            "user.email_same", "moving to the address it has is not a move");
        Check.Fails(await change.Handle(new ChangeMyEmailCommand(me.Id.Value, "taken@example.com", "mover-password-long"), default),
            "user.email_taken", "nor to one another account has");

        Check.Ok(await change.Handle(new ChangeMyEmailCommand(me.Id.Value, "moved@example.com", "mover-password-long"), default),
            "with the password, a link goes to the new address");
        Check.True(me.Email.Value == "mover@example.com" && me.PendingEmail?.Value == "moved@example.com",
            "and the account still signs in where it was");

        Check.Section("Email / the link moves it");

        Check.Fails(await confirm.Handle(new ConfirmEmailCommand("made-up"), default), "user.email_confirmation_invalid",
            "a token nobody was sent opens nothing, and says nothing about whose it might be");
        Check.Fails(await confirm.Handle(new ConfirmEmailCommand("  "), default), "user.email_confirmation_invalid",
            "nor does an empty one");

        var link = LatestLink(me);
        var moved = await confirm.Handle(new ConfirmEmailCommand(link), default);
        Check.True(moved.IsSuccess && moved.Value.Email == "moved@example.com" && moved.Value.UserId == me.Id.Value && moved.Value.Moved
                   && me.Email.Value == "moved@example.com" && me.EmailConfirmedAt is not null,
            "the link moves the account and says where to, and the new address is confirmed");
        Check.Fails(await confirm.Handle(new ConfirmEmailCommand(link), default), "user.email_confirmation_invalid",
            "the same link a second time opens nothing");

        Check.Section("Email / a link that waited too long, or was taken back");

        await change.Handle(new ChangeMyEmailCommand(me.Id.Value, "later@example.com", "mover-password-long"), default);
        var waited = LatestLink(me);
        w.Clock.Advance(EmailLinks.ValidFor + TimeSpan.FromMinutes(1));
        Check.Fails(await confirm.Handle(new ConfirmEmailCommand(waited), default), "user.email_confirmation_expired",
            "a link past its day has expired");
        Check.True(me.PendingEmail is null && me.Email.Value == "moved@example.com", "and the account stays where it is");

        await change.Handle(new ChangeMyEmailCommand(me.Id.Value, "dropped@example.com", "mover-password-long"), default);
        var dropped = LatestLink(me);
        Check.Ok(await cancel.Handle(new CancelEmailChangeCommand(me.Id.Value), default), "the owner takes the move back");
        Check.Fails(await confirm.Handle(new ConfirmEmailCommand(dropped), default), "user.email_confirmation_invalid",
            "and its link opens nothing");

        Check.Section("Email / an address taken while the link waited");

        await change.Handle(new ChangeMyEmailCommand(me.Id.Value, "contested@example.com", "mover-password-long"), default);
        var contested = LatestLink(me);
        var rival = Some.User().WithEmail("contested@example.com").Build();
        w.Users.Items[rival.Id] = rival;
        Check.Fails(await confirm.Handle(new ConfirmEmailCommand(contested), default), "user.email_taken",
            "when another account has the address by the time the link is opened, the move is refused with a sentence");
        Check.True(me.PendingEmail is null && me.Email.Value == "moved@example.com", "and dropped");

        Check.Section("Email / confirming the address it already has");

        var invited = Some.User().WithEmail("invited@example.com").AsRole(UserRole.Collaborator).Build();
        w.Users.Items[invited.Id] = invited;
        Check.Ok(await own.Handle(new ConfirmMyEmailCommand(invited.Id.Value), default), "a link goes to the address the account has");
        Check.Ok(await confirm.Handle(new ConfirmEmailCommand(LatestLink(invited)), default), "and opening it");
        Check.True(invited.EmailConfirmedAt is not null && invited.Email.Value == "invited@example.com", "confirms it where it is");
        Check.Fails(await own.Handle(new ConfirmMyEmailCommand(invited.Id.Value), default), "user.email_confirmed",
            "once confirmed, there is nothing more to confirm");
    }
}
