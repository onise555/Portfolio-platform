using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Infrastructure.Outbox;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// What the dispatcher does when delivery fails.
///
/// <para>The real method is run rather than a copy of its rules: a test that recomputed the
/// backoff would agree with itself and with nothing else. That is why <c>Dispatch</c> is internal
/// rather than private.</para>
/// </summary>
public static class OutboxResilienceTests
{
    private sealed class AlwaysFails : IOutboxMessageHandler
    {
        public string EventType { get; }
        public AlwaysFails(string eventType) => EventType = eventType;

        public Task Handle(OutboxMessage message, CancellationToken ct) =>
            throw new InvalidOperationException("the downstream is not there");
    }

    /// <summary>Succeeds, and counts how many times it was asked to.</summary>
    private sealed class Counts : IOutboxMessageHandler
    {
        public string EventType { get; }
        public int Calls { get; private set; }

        public Counts(string eventType) => EventType = eventType;

        public Task Handle(OutboxMessage message, CancellationToken ct)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// ARCHITECTURE 18 §30. The events used to be cleared before the transaction committed, and
    /// the doc's own words for why that passed were "correct by accident, not by design": it
    /// worked only because the outbox rows happened to stay in the change tracker after a failed
    /// save. This drives the accident on purpose - a save that fails, then succeeds - and asserts
    /// the two things the old order could not promise: nothing is forgotten, and nothing is
    /// delivered twice.
    /// </summary>
    public static async Task ClearedOnlyOnCommit(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Outbox / a failed save forgets nothing and duplicates nothing");

        await using var db = harness.NewContext();

        var before = await db.Outbox.CountAsync();

        var owner = new UserId(Guid.NewGuid());
        var portfolio = Portfolio.Create(
            owner,
            Slug.Create("commit-boundary").Value,
            Profile.Create("Boundary", "Engineer").Value,
            ContactInfo.Create(EmailAddress.Create("boundary@example.com").Value, null, null).Value).Value;

        db.Portfolios.Add(portfolio);
        await db.SaveChangesAsync();

        Check.True(await db.Outbox.CountAsync() == before,
            "creating a portfolio raises nothing to deliver");

        // One event to carry, and one row that cannot be written: the slug is already taken, and
        // the index says so. Both go into the same SaveChanges.
        Check.Ok(portfolio.Publish(clock), "the portfolio is published, which raises an event");
        Check.True(portfolio.DomainEvents.Count == 1, "and the event is sitting on the aggregate");

        var collides = Portfolio.Create(
            owner,
            Slug.Create("commit-boundary").Value,
            Profile.Create("Collides", "Engineer").Value,
            ContactInfo.Create(EmailAddress.Create("collides@example.com").Value, null, null).Value).Value;

        db.Portfolios.Add(collides);

        var failed = false;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            failed = true;
        }

        Check.True(failed, "the save fails on the duplicate slug");

        Check.True(portfolio.DomainEvents.Count == 1,
            $"and the event is still on the aggregate rather than cleared into nothing "
            + $"(count {portfolio.DomainEvents.Count})");

        Check.True(await harness.NewContext().Outbox.CountAsync() == before,
            "nothing reached the outbox table, because nothing committed");

        // Remove the row that could not be written and let the same context try again.
        db.Entry(collides).State = EntityState.Detached;
        await db.SaveChangesAsync();

        var after = await harness.NewContext().Outbox.CountAsync();

        Check.True(after == before + 1,
            $"the retry writes the event exactly once ({after - before} row(s) added, not two)");

        Check.True(portfolio.DomainEvents.Count == 0,
            "and only now does the aggregate forget it");
    }

    public static async Task Inbox(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Outbox / a retry does not re-run what already succeeded");

        Guid id;
        await using (var db = harness.NewContext())
        {
            var message = new OutboxMessage
            {
                Type = "InboxProbe",
                Payload = "{}",
                OccurredAt = clock.UtcNow
            };
            db.Outbox.Add(message);
            await db.SaveChangesAsync();
            id = message.MessageId;
        }

        var options = new OutboxOptions { MaxAttempts = 5, RetryBackoff = TimeSpan.Zero };

        // Two handlers on one message: the first works, the second does not. Without an inbox
        // the retry runs both again, and the first one's side effect happens twice - which for
        // an email handler means the reader gets two emails for one event.
        var good = new Counts("InboxProbe");
        var bad = new AlwaysFails("InboxProbe");

        await DispatchWith(harness, clock, options, good, bad);
        Check.True(good.Calls == 1, "the working handler ran once");

        await DispatchWith(harness, clock, options, good, bad);
        Check.True(good.Calls == 1,
            "and did not run again on the retry, because the inbox remembers it succeeded");

        await using (var db = harness.NewContext())
        {
            var recorded = await db.ProcessedMessages
                .Where(p => p.MessageId == id)
                .ToListAsync();

            Check.True(recorded.Count == 1,
                "exactly the handler that succeeded is recorded, not the one that threw");
            Check.True(recorded[0].Handler == nameof(Counts),
                "and it is recorded under its own name, so each handler is tracked separately");
        }

        // The failing handler is still retried: the inbox must not turn one failure into silence.
        var message2 = await Read(harness, id);
        Check.True(message2.ProcessedAt is null && message2.Attempts == 2,
            "the message is still unprocessed and has counted both attempts");
    }

    private static async Task DispatchWith(
        SqliteHarness harness, FixedClock clock, OutboxOptions options,
        params IOutboxMessageHandler[] handlers)
    {
        await using var db = harness.NewContext();

        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton<IDateTimeProvider>(clock);

        foreach (var handler in handlers) services.AddSingleton(handler);

        var dispatcher = new OutboxDispatcher(
            new SingleScopeFactory(services.BuildServiceProvider()),
            Options.Create(options),
            NullLogger<OutboxDispatcher>.Instance);

        await dispatcher.Dispatch(options, default);
    }

    /// <summary>
    /// A row another instance is working on is left alone, and a lease that expired is not.
    ///
    /// <para>The dispatcher guarded itself with a <c>static SemaphoreSlim</c>: a promise about one
    /// process that says nothing about two. A second replica read the same unprocessed rows and
    /// delivered every one of them twice. The Inbox catches that on the consuming side, keyed on
    /// message and handler - but an outbound effect, an email sent or a Telegram note posted, has
    /// already left by the time the Inbox is consulted.</para>
    ///
    /// <para>Asserted by holding a claim rather than by racing two dispatchers: a race would pass
    /// most of the time on a fast machine whether the claim worked or not.</para>
    ///
    /// <para>What this proves, stated precisely, because it was checked: the claim is enforced in
    /// two places - the candidate filter and the condition on the UPDATE - and either one alone is
    /// enough to keep this test green. Removing one and re-running still passes. It fails when
    /// both are gone, which is what "the claim mechanism is absent" means. The redundancy is
    /// deliberate: the filter is what makes the common case cheap, and the UPDATE condition is
    /// what makes it correct when two instances arrive between the two statements.</para>
    /// </summary>
    public static async Task Leases(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Outbox / a claimed message belongs to whoever claimed it");

        long sequence;

        await using (var db = harness.NewContext())
        {
            var message = new OutboxMessage
            {
                Type = "LeaseProbe",
                Payload = "{}",
                OccurredAt = clock.UtcNow,
            };

            db.Outbox.Add(message);
            await db.SaveChangesAsync();
            sequence = message.Sequence;
        }

        var options = new OutboxOptions { MaxAttempts = 3 };
        var counter = new CountingHandler("LeaseProbe");

        // Another instance took it thirty seconds ago and holds it for another ninety.
        await using (var db = harness.NewContext())
        {
            var message = await db.Outbox.FirstAsync(m => m.Sequence == sequence);
            message.ClaimedBy = "another-instance";
            message.ClaimedUntil = clock.UtcNow.AddMinutes(1.5);
            await db.SaveChangesAsync();
        }

        await DispatchWith(harness, clock, options, counter);

        Check.True(counter.Calls == 0,
            $"a message another instance holds is not delivered again ({counter.Calls} call(s))");

        // And the other half, which matters as much: a process that died holding a claim must not
        // hold it forever. The lease expires and the row comes back on its own.
        clock.Advance(TimeSpan.FromMinutes(2));
        await DispatchWith(harness, clock, options, counter);

        Check.True(counter.Calls == 1,
            $"and is delivered once the claim expires, not stranded ({counter.Calls} call(s))");

        await using (var db = harness.NewContext())
        {
            var message = await db.Outbox.FirstAsync(m => m.Sequence == sequence);

            Check.True(message.ProcessedAt is not null, "the message is marked delivered");
            Check.True(message.ClaimedBy is null && message.ClaimedUntil is null,
                "and the claim is handed back, because nobody is working on it any more");
        }
    }

    /// <summary>Counts deliveries, so "exactly once" is a number rather than an impression.</summary>
    private sealed class CountingHandler : IOutboxMessageHandler
    {
        public CountingHandler(string eventType) => EventType = eventType;

        public string EventType { get; }

        public int Calls { get; private set; }

        public Task Handle(OutboxMessage message, CancellationToken ct)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// A burst is drained in one go. One batch a poll held a long queue in front of everything
    /// behind it: an owner saving a layout part by part raised seven hundred cache evictions, and
    /// the password reset requested after them waited over ten minutes for its turn.
    /// </summary>
    public static async Task Drains(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Outbox / a burst is drained, not taken one batch a poll");

        var options = new OutboxOptions { BatchSize = 20, MaxAttempts = 3 };
        var burst = new Counts("BurstProbe");
        var behind = new Counts("ResetProbe");
        for (var i = 0; i < 41; i++) await Enqueue(harness, clock, "BurstProbe", "{}");
        var reset = await Enqueue(harness, clock, "ResetProbe", "{}");

        await using (var db = harness.NewContext())
        {
            var services = new ServiceCollection();
            services.AddSingleton(db);
            services.AddSingleton<IDateTimeProvider>(clock);
            services.AddSingleton<IOutboxMessageHandler>(burst);
            services.AddSingleton<IOutboxMessageHandler>(behind);

            var dispatcher = new OutboxDispatcher(
                new SingleScopeFactory(services.BuildServiceProvider()),
                Options.Create(options),
                NullLogger<OutboxDispatcher>.Instance);

            var claimed = await dispatcher.Drain(options, default);

            Check.True(burst.Calls == 41 && behind.Calls == 1,
                $"one drain delivers the whole burst and what waited behind it ({burst.Calls} of 41, {behind.Calls} of 1)");
            Check.True(claimed >= 42,
                $"batch after batch while each came back full, not one a poll ({claimed} claimed)");
        }

        Check.True((await Read(harness, reset)).ProcessedAt is not null,
            "and the message behind the burst is marked delivered");
    }

    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Outbox / what happens when delivery fails");

        Guid id;
        await using (var db = harness.NewContext())
        {
            var message = new OutboxMessage
            {
                Type = "ProbeEvent",
                Payload = "{}",
                OccurredAt = clock.UtcNow
            };
            db.Outbox.Add(message);
            await db.SaveChangesAsync();
            id = message.MessageId;
        }

        var options = new OutboxOptions
        {
            MaxAttempts = 3,
            RetryBackoff = TimeSpan.FromMinutes(1),
            MaxRetryBackoff = TimeSpan.FromMinutes(4)
        };

        await Dispatch(harness, clock, options);

        var first = await Read(harness, id);
        Check.True(first.Attempts == 1 && first.NextAttemptAt == clock.UtcNow.AddMinutes(1),
            "a first failure waits a minute rather than retrying on the next poll");
        Check.True(first.LastError!.Contains("not there"), "and records why");

        // The whole point of the delay: the row is skipped while it holds.
        await Dispatch(harness, clock, options);
        Check.True((await Read(harness, id)).Attempts == 1,
            "the message is not touched again until its delay has passed");

        clock.Advance(TimeSpan.FromMinutes(2));
        await Dispatch(harness, clock, options);
        var second = await Read(harness, id);
        Check.True(second.Attempts == 2 && second.NextAttemptAt == clock.UtcNow.AddMinutes(2),
            "the second delay doubles rather than repeating");

        clock.Advance(TimeSpan.FromMinutes(3));
        await Dispatch(harness, clock, options);
        var parked = await Read(harness, id);

        Check.True(parked.Attempts == 3 && parked.IsParked,
            "the last attempt parks the message rather than letting it vanish from the filter");
        Check.True(!parked.IsPending,
            "a parked message is neither pending nor processed: it is the state that needs a person");

        clock.Advance(TimeSpan.FromDays(1));
        await Dispatch(harness, clock, options);
        Check.True((await Read(harness, id)).Attempts == 3,
            "and it is never picked up again on its own, however long anyone waits");

        Check.Section("Outbox / a parked message is not hiding in the pending list");

        // ARCHITECTURE 18, item 29. The reader had one flag, pendingOnly, and it meant "not
        // processed" - which included the messages that had given up. So the list that exists to
        // show what is waiting showed a permanent failure as though it had just arrived, and the
        // filter lost the only signal it was there to carry.
        await using (var db = harness.NewContext())
        {
            var reader = new Folio.Infrastructure.Outbox.OutboxReader(db);
            var page = Folio.Application.Common.PageRequest.Of(1, 50);

            var pending = await reader.List(
                Folio.Application.Abstractions.OutboxView.Pending, page, default);
            var parkedOnly = await reader.List(
                Folio.Application.Abstractions.OutboxView.Parked, page, default);
            var everything = await reader.List(
                Folio.Application.Abstractions.OutboxView.All, page, default);

            Check.True(parkedOnly.Items.Any(m => m.MessageId == id),
                "the parked message is findable by asking for parked ones");
            Check.True(pending.Items.All(m => m.MessageId != id),
                "and is not in the pending list, because it is not waiting for anything");
            Check.True(everything.Items.Any(m => m.MessageId == id),
                "while asking for everything still shows it");

            // The distinction the item is about: the two views have to differ, or splitting them
            // achieved nothing.
            Check.True(parkedOnly.TotalCount > 0 && pending.TotalCount != everything.TotalCount,
                $"and the three views really are different ({pending.TotalCount} pending, "
                + $"{parkedOnly.TotalCount} parked, {everything.TotalCount} in total)");
        }
    }

    private static async Task Dispatch(SqliteHarness harness, FixedClock clock, OutboxOptions options)
    {
        await using var db = harness.NewContext();

        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton<IDateTimeProvider>(clock);
        services.AddSingleton<IOutboxMessageHandler>(new AlwaysFails("ProbeEvent"));

        var dispatcher = new OutboxDispatcher(
            new SingleScopeFactory(services.BuildServiceProvider()),
            Options.Create(options),
            NullLogger<OutboxDispatcher>.Instance);

        await dispatcher.Dispatch(options, default);
    }

    /// <summary>
    /// A message whose handler declared its payload a secret is cleared once it can do no more
    /// work - and one that did not is kept.
    ///
    /// <para>Outbox rows are marked processed, never deleted, which is what makes the outbox
    /// auditable and is right for every message except one carrying a credential.
    /// <c>PasswordResetRequested</c> holds a plaintext reset token, and <c>User</c> stores only
    /// its digest precisely so that reading the database does not let somebody mint a reset for
    /// any account. The outbox handed them one anyway, and kept handing it over, because nothing
    /// ever removes a row.</para>
    ///
    /// <para>Both directions, and both terminal states. A redaction that fired on everything
    /// would destroy the audit trail this table exists to be; one that fired only on delivery
    /// would leave the token behind on exactly the messages that failed.</para>
    /// </summary>
    public static async Task Redaction(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Outbox / a credential does not outlive its message");

        // A batch large enough to reach these rows. Everything above this in the suite has been
        // writing to the same outbox, so by now there are dozens of pending messages ahead of
        // them and the default batch of twenty never gets this far - the first version of this
        // check dispatched, touched nothing at all, and reported that the payload had not been
        // cleared. That reads exactly like the bug it was written to catch.
        //
        // Safe because this runs last: the older rows are swept, and nothing after this looks at
        // them.
        var options = new OutboxOptions
        {
            MaxAttempts = 1,
            BatchSize = 1000,
            RetryBackoff = TimeSpan.FromMinutes(1),
            MaxRetryBackoff = TimeSpan.FromMinutes(4),
        };

        // ---- delivered ----
        var secret = await Enqueue(harness, clock, "SecretEvent", "{\"token\":\"plaintext-abc\"}");
        var ordinary = await Enqueue(harness, clock, "OrdinaryEvent", "{\"slug\":\"a-page\"}");

        await DispatchWith(harness, clock, options,
            new Sensitive("SecretEvent"), new Harmless("OrdinaryEvent"));

        var cleared = await Read(harness, secret);
        var kept = await Read(harness, ordinary);

        Check.True(cleared.ProcessedAt is not null && kept.ProcessedAt is not null,
            $"both messages were delivered (secret: processed={cleared.ProcessedAt}, "
            + $"parked={cleared.ParkedAt}, attempts={cleared.Attempts}, err={cleared.LastError}; "
            + $"ordinary: processed={kept.ProcessedAt}, attempts={kept.Attempts})");

        Check.True(cleared.Payload.Length == 0,
            cleared.Payload.Length == 0
                ? "the secret payload is cleared once it has been delivered"
                : $"the plaintext token is still in the outbox after delivery: {cleared.Payload}");

        Check.True(kept.Payload.Contains("a-page", StringComparison.Ordinal),
            kept.Payload.Contains("a-page", StringComparison.Ordinal)
                ? "while an ordinary message keeps its body, so the outbox stays auditable"
                : "an ordinary payload was destroyed too - the audit trail is the point of "
                  + "keeping these rows");

        // ---- parked ----
        //
        // The half that is easy to miss. Parked is terminal: this message will never be
        // delivered, so a credential nobody is going to use must not stay readable for it.
        var doomed = await Enqueue(harness, clock, "SecretEvent", "{\"token\":\"plaintext-xyz\"}");

        await DispatchWith(harness, clock, options, new Sensitive("SecretEvent", throws: true));

        var parked = await Read(harness, doomed);

        Check.True(parked.ParkedAt is not null,
            $"a failing secret message parks after {options.MaxAttempts} attempt(s)");

        Check.True(parked.Payload.Length == 0,
            parked.Payload.Length == 0
                ? "and its payload is cleared too, because parked is as terminal as delivered"
                : $"a parked message kept its token forever: {parked.Payload}");
    }

    /// <summary>
    /// A parked message can be sent round again, and only one that still has something to send.
    ///
    /// <para>The dispatcher parks a message after its last attempt and logs that nothing will retry
    /// it "until somebody releases it" - and until now nobody could, short of a SQL client. Driven
    /// through the real dispatcher on both sides of the release, because what matters is not that
    /// four columns changed but that the dispatcher then picks the row up and delivers it.</para>
    ///
    /// <para>After <see cref="Redaction"/>, which sweeps the queue, so the batches here contain
    /// only the rows this writes.</para>
    /// </summary>
    public static async Task Retry(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Outbox / a parked message can be released, and a delivered one cannot");

        var options = new OutboxOptions
        {
            MaxAttempts = 1,
            BatchSize = 1000,
            RetryBackoff = TimeSpan.FromMinutes(1),
            MaxRetryBackoff = TimeSpan.FromMinutes(4),
        };

        var flaky = new Flaky("RetryEvent") { Failing = true };

        async Task<Application.Abstractions.OutboxRetryOutcome> RetryOf(Guid id)
        {
            await using var db = harness.NewContext();
            return await new OutboxRetry(db).Retry(id, default);
        }

        // ---- parked, then released, then delivered ----
        var stuck = await Enqueue(harness, clock, "RetryEvent", "{\"slug\":\"a-page\"}");
        await DispatchWith(harness, clock, options, flaky);

        var parked = await Read(harness, stuck);
        Check.True(parked.ParkedAt is not null && parked.Attempts == 1 && parked.LastError is not null,
            $"a failing message parks (parked={parked.ParkedAt}, attempts={parked.Attempts})");

        Check.True(await RetryOf(stuck) == Application.Abstractions.OutboxRetryOutcome.Released,
            "a person releases it");

        var released = await Read(harness, stuck);
        Check.True(released.IsPending && released.Attempts == 0 && released.NextAttemptAt is null,
            "pending again, with its whole attempt budget back and due on the next poll");
        Check.True(released.LastError == parked.LastError,
            "and the last error kept, so the reason it stopped is still readable while it goes round");

        flaky.Failing = false;
        await DispatchWith(harness, clock, options, flaky);

        var delivered = await Read(harness, stuck);
        Check.True(delivered.ProcessedAt is not null && delivered.LastError is null,
            "the dispatcher then delivers it, and the delivery clears the error the release kept");

        Check.True(await RetryOf(stuck) == Application.Abstractions.OutboxRetryOutcome.AlreadyProcessed,
            "a delivered message is refused, because sending it again would send it twice");
        Check.True((await Read(harness, stuck)).ProcessedAt == delivered.ProcessedAt,
            "and the refusal leaves it as delivered");

        Check.True(await RetryOf(Guid.NewGuid()) == Application.Abstractions.OutboxRetryOutcome.NotFound,
            "an id no message carries is reported as not found");

        // ---- waiting out a backoff ----
        var patient = new OutboxOptions
        {
            MaxAttempts = 5,
            BatchSize = 1000,
            RetryBackoff = TimeSpan.FromMinutes(1),
            MaxRetryBackoff = TimeSpan.FromMinutes(4),
        };

        flaky.Failing = true;
        var waiting = await Enqueue(harness, clock, "RetryEvent", "{\"slug\":\"another-page\"}");
        await DispatchWith(harness, clock, patient, flaky);

        var backingOff = await Read(harness, waiting);
        Check.True(backingOff.IsPending && backingOff.NextAttemptAt > clock.UtcNow,
            "a message that failed once waits out its backoff");

        Check.True(await RetryOf(waiting) == Application.Abstractions.OutboxRetryOutcome.MadeDue,
            "and a retry makes it due now instead");

        var due = await Read(harness, waiting);
        Check.True(due.NextAttemptAt is null && due.Attempts == 1,
            "with the attempt it already spent still counted - hurrying a message is not forgiving it");

        flaky.Failing = false;
        await DispatchWith(harness, clock, patient, flaky);
        Check.True((await Read(harness, waiting)).ProcessedAt is not null,
            "so the very next poll delivers it, without the clock having moved");

        // ---- parked with its credential cleared ----
        var secret = await Enqueue(harness, clock, "SecretRetry", "{\"token\":\"plaintext-retry\"}");
        await DispatchWith(harness, clock, options, new Sensitive("SecretRetry", throws: true));

        Check.True(await RetryOf(secret) == Application.Abstractions.OutboxRetryOutcome.Redacted,
            "a parked message whose credential was cleared is refused: nothing is left to deliver");
        Check.True((await Read(harness, secret)).ParkedAt is not null,
            "and it stays parked rather than failing five more times on an empty body");
    }

    private sealed class Flaky : IOutboxMessageHandler
    {
        public Flaky(string eventType) => EventType = eventType;

        public string EventType { get; }

        public bool Failing { get; set; }

        public Task Handle(OutboxMessage message, CancellationToken ct) =>
            Failing ? Task.FromException(new InvalidOperationException("downstream is down")) : Task.CompletedTask;
    }

    private static async Task<Guid> Enqueue(
        SqliteHarness harness, FixedClock clock, string type, string payload)
    {
        await using var db = harness.NewContext();
        var message = new OutboxMessage { Type = type, Payload = payload, OccurredAt = clock.UtcNow };
        db.Outbox.Add(message);
        await db.SaveChangesAsync();
        return message.MessageId;
    }

    private sealed class Sensitive : IOutboxMessageHandler, IRedactAfterHandling
    {
        private readonly bool _throws;

        public Sensitive(string eventType, bool throws = false)
        {
            EventType = eventType;
            _throws = throws;
        }

        public string EventType { get; }

        public Task Handle(OutboxMessage message, CancellationToken ct) =>
            _throws ? Task.FromException(new InvalidOperationException("no")) : Task.CompletedTask;
    }

    private sealed class Harmless : IOutboxMessageHandler
    {
        public Harmless(string eventType) => EventType = eventType;

        public string EventType { get; }

        public Task Handle(OutboxMessage message, CancellationToken ct) => Task.CompletedTask;
    }

    private static async Task<OutboxMessage> Read(SqliteHarness harness, Guid id)
    {
        await using var db = harness.NewContext();
        return await db.Outbox.FirstAsync(m => m.MessageId == id);
    }

    /// <summary>The dispatcher asks for a scope; the test has one context and hands that back.</summary>
    private sealed class SingleScopeFactory : IServiceScopeFactory, IServiceScope
    {
        public SingleScopeFactory(IServiceProvider provider) => ServiceProvider = provider;

        public IServiceProvider ServiceProvider { get; }

        public IServiceScope CreateScope() => this;

        public void Dispose() { }
    }
}
