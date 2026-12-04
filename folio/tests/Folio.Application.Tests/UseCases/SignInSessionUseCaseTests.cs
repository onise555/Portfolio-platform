using Folio.Application.Auth;
using Folio.Application.Users;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// Where an account is signed in: a session per sign-in, a notice when the device is new, the list
/// the account screen shows, and signing exactly one of them out.
/// </summary>
public static class SignInSessionUseCaseTests
{
    private const string Laptop = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36";
    private const string Phone = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1";

    public static async Task Run()
    {
        var w = new TestWorld();

        var owner = Some.User().WithEmail("sessions-owner@example.com").Named("Onise").Build();
        var other = Some.User().WithEmail("sessions-other@example.com").Build();
        foreach (var u in new[] { owner, other }) w.Users.Items[u.Id] = u;

        var start = new StartSignInSessionHandler(w.Users, w.Sessions, w.Uow, w.Clock);
        var list = new ListSignInSessionsHandler(w.Users, w.Sessions, w.Clock);
        var end = new EndSignInSessionHandler(w.Users, w.Sessions, w.Uow, w.Clock);

        StartSignInSessionCommand Sign(Guid user, string device, string agent) =>
            new(user, device, agent, "Tbilisi", "GE", Persistent: true);

        SignInSession Session(Guid id) => w.Sessions.Items.Single(s => s.Id.Value == id);

        Check.Section("Sessions / a sign-in starts one, and a new device is news");

        Check.Fails(await start.Handle(Sign(owner.Id.Value, "  ", Laptop), default),
            "session.device_token", "a sign-in that names no device is refused rather than recorded as nowhere");

        var first = (await start.Handle(Sign(owner.Id.Value, "laptop-token", Laptop), default)).Value;
        Check.True(Session(first).DomainEvents.Count == 0,
            "an account's first sign-in is not news: there is nothing to compare it with");
        Check.True(Session(first).Device == "Windows PC" && Session(first).Browser == "Chrome"
                   && Session(first).City == "Tbilisi" && Session(first).Stamp == owner.SecurityStamp,
            "the session holds the device, the place, and the stamp it was issued under");
        Check.True(Session(first).DeviceDigest == SignInSession.DigestOf("laptop-token")
                   && !w.Sessions.Items.Any(s => s.DeviceDigest.Contains("laptop", StringComparison.Ordinal)),
            "the device cookie is kept only as its digest");

        w.Clock.Advance(TimeSpan.FromHours(1));
        var again = (await start.Handle(Sign(owner.Id.Value, "laptop-token", Laptop), default)).Value;
        Check.True(Session(again).DomainEvents.Count == 0, "the same browser signing in again is not news either");
        Check.True(Session(first).EndedAt == w.Clock.UtcNow && Session(again).EndedAt is null,
            "and whatever it held before is closed: one browser is one row however often it signs in");

        var phone = (await start.Handle(Sign(owner.Id.Value, "phone-token", Phone), default)).Value;
        var raised = Session(phone).DomainEvents.OfType<SignedInFromNewDevice>().SingleOrDefault();
        Check.True(raised is { Device: "iPhone", Browser: "Safari", City: "Tbilisi", Country: "GE" } && raised.SessionId.Value == phone,
            "a browser the account has never used raises the notice, naming the session to end");

        var foreign = (await start.Handle(Sign(other.Id.Value, "phone-token", Phone), default)).Value;
        Check.True(Session(foreign).DomainEvents.Count == 0,
            "a device is known per account: the same browser is not news to an account that never saw it before - it has no history yet");

        Check.Section("Sessions / the account screen's list");

        var listed = (await list.Handle(new ListSignInSessionsQuery(owner.Id.Value, again), default)).Value;
        Check.True(listed.Count == 2 && listed[0].Id == again && listed[0].Current
                   && listed.Count(s => s.Current) == 1,
            "every open session of the account, this one first and marked");
        Check.True(listed.All(s => s.Id != foreign), "and none of anybody else's");
        Check.True(listed.Single(s => s.Id == phone) is { Class: "Phone", Device: "iPhone", Browser: "Safari", Country: "GE", Persistent: true },
            "each says what the screen draws: the icon's class, the device, the browser, the place");

        Check.Section("Sessions / signing exactly one out");

        Check.Fails(await end.Handle(new EndSignInSessionCommand(other.Id.Value, phone), default),
            "session.not_found", "another account's session answers not-found, the same as one that does not exist");
        Check.Fails(await end.Handle(new EndSignInSessionCommand(owner.Id.Value, Guid.NewGuid()), default),
            "session.not_found", "and so does an id that was never issued");

        Check.Ok(await end.Handle(new EndSignInSessionCommand(owner.Id.Value, phone), default), "the phone is signed out");
        Check.Ok(await end.Handle(new EndSignInSessionCommand(owner.Id.Value, phone), default),
            "signing it out again is not an error: it is out");

        listed = (await list.Handle(new ListSignInSessionsQuery(owner.Id.Value, again), default)).Value;
        Check.True(listed.Count == 1 && listed[0].Id == again, "and it leaves the list while the laptop stays");

        Check.Section("Sessions / the stamp still ends them all at once");

        owner.SignOutEverywhere();
        listed = (await list.Handle(new ListSignInSessionsQuery(owner.Id.Value, again), default)).Value;
        Check.True(listed.Count == 0,
            "after the stamp turns, no session issued under the old one is listed - each is over without a write");

        var after = (await start.Handle(Sign(owner.Id.Value, "laptop-token", Laptop), default)).Value;
        listed = (await list.Handle(new ListSignInSessionsQuery(owner.Id.Value, after), default)).Value;
        Check.True(listed.Count == 1 && listed[0].Id == after, "and the next sign-in starts afresh under the new one");

        Check.Section("Sessions / the session that turned the stamp follows it");

        var follow = new FollowStampHandler(w.Users, w.Sessions, w.Uow);
        owner.SignOutEverywhere();
        Check.Ok(await follow.Handle(new FollowStampCommand(owner.Id.Value, after), default),
            "a password changed from this browser: its session takes the new stamp");
        listed = (await list.Handle(new ListSignInSessionsQuery(owner.Id.Value, after), default)).Value;
        Check.True(listed.Count == 1 && listed[0].Id == after, "and stays open, alone");
        Check.Fails(await follow.Handle(new FollowStampCommand(other.Id.Value, after), default),
            "session.not_found", "nobody else's session can be made to follow their stamp");
        Check.Fails(await follow.Handle(new FollowStampCommand(owner.Id.Value, phone), default),
            "session.ended", "and a signed-out one is not brought back by it");

        Check.Section("Sessions / an unused device is forgotten after three months");

        w.Clock.Advance(SignInSession.Remembered + TimeSpan.FromDays(1));
        var returning = (await start.Handle(Sign(owner.Id.Value, "phone-token", Phone), default)).Value;
        Check.True(w.Sessions.Items.Count(s => s.UserId == owner.Id) == 1 && Session(returning).DomainEvents.Count == 0,
            "signing in prunes what the account has not used for the window; with nothing left to compare, it is a first sign-in again");

        w.Clock.Advance(TimeSpan.FromDays(1));
        var newer = (await start.Handle(Sign(owner.Id.Value, "laptop-token", Laptop), default)).Value;
        Check.True(Session(newer).DomainEvents.OfType<SignedInFromNewDevice>().Any(),
            "and a browser last used before the window is a new device again");

        Check.Section("Sessions / an erased account's sessions go with it");

        var admin = Some.User().WithEmail("sessions-admin@example.com").AsRole(UserRole.Administrator).Build();
        w.Users.Items[admin.Id] = admin;
        Check.True(w.Sessions.Items.Any(s => s.UserId == other.Id), "the other account has a session");
        Check.Ok(await new DeleteUserHandler(w.Users, w.Portfolios, w.Sessions, w.Uow)
                .Handle(new DeleteUserCommand(admin.Id.Value, other.Id.Value), default),
            "an administrator erases the other account");
        Check.True(!w.Sessions.Items.Any(s => s.UserId == other.Id),
            "and where it signed in from is forgotten with the person");

        Check.Fails(await start.Handle(Sign(other.Id.Value, "phone-token", Phone), default),
            "auth.account_gone", "an erased account starts no session, and is told it is gone");
    }
}
