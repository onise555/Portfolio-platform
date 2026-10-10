using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.Infrastructure.Persistence.Repositories;
using Folio.Infrastructure.Security;
using Folio.TestKit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// "Last seen" without the request paying for it: noted in memory, written by a background pass,
/// forward only - and the one read the cookie check makes brings the account with the session.
/// </summary>
public static class SessionActivityTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Sessions / the cookie check reads the session and the account together");

        var user = User.Register(EmailAddress.Create("activity@example.com").Value, "Activity", UserRole.Owner, clock).Value;
        var session = SignInSession.Start(user.Id, SignInSession.DigestOf("activity-device"),
            SignInDevice.FromUserAgent(null), null, null, false, user.SecurityStamp, false, clock).Value;

        await using (var db = harness.NewContext())
        {
            db.Users.Add(user);
            db.SignInSessions.Add(session);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var found = await new SignInSessionRepository(db).GetWithAccount(session.Id, default);
            Check.True(found is { } pair && pair.Session.Id == session.Id && pair.Account.Id == user.Id,
                "one read answers with both");
            Check.True(db.ChangeTracker.Entries<User>().Any(e => e.Entity.Id == user.Id),
                "and the account is tracked, so the handler's own load of the actor is free");
            Check.True(await new SignInSessionRepository(db).GetWithAccount(new SignInSessionId(Guid.NewGuid()), default) is null,
                "an id with no session finds nothing");
        }

        Check.Section("Sessions / \"last seen\" is noted, then written once a minute");

        var activity = new SessionActivity();
        var started = clock.UtcNow;

        activity.Seen(session.Id, started.AddMinutes(6));
        activity.Seen(session.Id, started.AddMinutes(9));
        activity.Seen(session.Id, started.AddMinutes(7));

        var services = new ServiceCollection()
            .AddScoped<ISignInSessionRepository>(_ => new SignInSessionRepository(harness.NewContext()))
            .BuildServiceProvider();

        var writer = new SessionActivityWriter(activity, services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<SessionActivityWriter>.Instance);

        Check.True(await writer.Flush(default) == 1, "three uses of one session are one write");

        await using (var db = harness.NewContext())
        {
            var stored = await db.SignInSessions.FindAsync(session.Id);
            Check.True(stored!.LastSeenAt == started.AddMinutes(9), "of the latest moment, whatever order they were noted in");
        }

        Check.True(await writer.Flush(default) == 0, "and the buffer is empty after it");

        activity.Seen(session.Id, started.AddMinutes(8));
        await writer.Flush(default);

        await using (var db = harness.NewContext())
        {
            var stored = await db.SignInSessions.FindAsync(session.Id);
            Check.True(stored!.LastSeenAt == started.AddMinutes(9), "a moment older than the one written moves nothing back");
        }
    }
}
