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
