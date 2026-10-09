using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Users;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// A new account is welcomed, at its own address, by name.
///
/// <para>The last event on the "raised with nothing listening" list. Everything it needed was
/// already there - the sender, the outbox, the event - and the allowance said as much; what was
/// missing was the message. Driven through the real handler against a user that exists, one that
/// does not, and a mail server that refuses, because those are the three things that can happen
/// between the registration and the delivery.</para>
/// </summary>
public static class WelcomeEmailTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Welcome / a new account is written to");

        var user = User.Register(
            EmailAddress.Create("newcomer@example.com").Value, "Nino", UserRole.Owner, clock).Value;

        var raised = user.DomainEvents.OfType<UserRegistered>().Single();

        await using (var db = harness.NewContext())
        {
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }

        var recorder = new Recorder();

        await Deliver(harness, raised, recorder);

        Check.True(recorder.Sent is not null,
            recorder.Sent is not null
                ? "registering an account sends a welcome email"
                : "nothing was sent - the event went to the outbox and was dispatched to nobody, "
                  + "which is what it did for the whole life of the allowance");

        Check.True(recorder.Sent?.Address == "newcomer@example.com",
            $"to the address that registered ({recorder.Sent?.Address})");

        Check.True(recorder.Sent?.Body.Contains("Nino", StringComparison.Ordinal) == true,
            "and it greets them by the name they gave");

        Check.True(recorder.Sent?.Body.Contains("/admin", StringComparison.Ordinal) == true,
            "and says where to sign in, which is the one thing a new owner does next");

        // Registered and deleted before the dispatcher got to it. Nothing to send, nothing to
        // throw: a parked welcome for an account that no longer exists is work for a person
        // with no outcome.
        var gone = new Recorder();
        var threw = false;

        try
        {
            await Deliver(harness, new UserRegistered(UserId.New(), clock.UtcNow), gone);
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        Check.True(gone.Sent is null && !threw,
            "an account that is gone before the message arrives is skipped, not thrown on");

        // Erased rather than gone: the row stays, with a placeholder address nobody reads. Writing
        // to it is a bounce against the sender's reputation.
        var erasedUser = User.Register(
            EmailAddress.Create("short.stay@example.com").Value, "Levan", UserRole.Owner, clock).Value;
        var erasedEvent = erasedUser.DomainEvents.OfType<UserRegistered>().Single();
        erasedUser.Erase();
        await using (var db = harness.NewContext())
        {
            db.Users.Add(erasedUser);
            await db.SaveChangesAsync();
        }

        var erased = new Recorder();
        await Deliver(harness, erasedEvent, erased);
        Check.True(erased.Sent is null,
            erased.Sent is null
                ? "and an account erased before the message arrives is not written to"
                : $"the welcome went to the erased placeholder ({erased.Sent?.Address})");

        // The mail server refuses. There is no secret in a welcome note, so this one is retried
        // like everything else rather than dropped like the reset mail.
        var refused = false;

        try
        {
            await Deliver(harness, raised, new Recorder(fails: true));
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }

        Check.True(refused, "a refused send is thrown so the outbox retries it");
    }

    private static async Task Deliver(SqliteHarness harness, UserRegistered raised, Recorder recorder)
    {
        await using var db = harness.NewContext();

        var handler = new WelcomeEmailHandler(
            db, new INotificationSender[] { recorder }, NullLogger<WelcomeEmailHandler>.Instance);

        await handler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(UserRegistered),
            Payload = JsonStore.WriteObject(raised),
        }, CancellationToken.None);
    }

    private sealed class Recorder : INotificationSender
    {
        private readonly bool _fails;

        public Recorder(bool fails = false) => _fails = fails;

        public (string Address, string Subject, string Body)? Sent { get; private set; }

        public Channel Channel => Channel.Email;

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            if (_fails)
                return Task.FromResult(Result.Fail(
                    new Error("email.unreachable", "The mail server could not be reached.")));

            Sent = (address, subject, body);
            return Task.FromResult(Result.Ok());
        }
    }
}
