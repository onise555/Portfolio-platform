using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.Infrastructure.Idempotency;
using Folio.Infrastructure.Outbox;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The sweeper that keeps two write-once tables from growing forever.
///
/// <para>A sweep is only worth having if it deletes the right rows, so both halves are asserted:
/// what goes, and what stays. A sweeper that deleted everything would pass a test that only
/// counted deletions.</para>
/// </summary>
public static class IdempotencySweepTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Idempotency / sweeping old records");

        var options = new IdempotencyOptions { Retention = TimeSpan.FromHours(24) };
        var now = clock.UtcNow;

        var oldActor = Guid.NewGuid();
        var freshActor = Guid.NewGuid();
        var oldMessage = Guid.NewGuid();
        var freshMessage = Guid.NewGuid();

        await using (var db = harness.NewContext())
        {
            // Two days old: past the window either way.
            db.IdempotencyRecords.Add(new IdempotencyRecord(
                "stale", oldActor, "POST /api/portfolios", new string('a', 64),
                201, "/api/v1/portfolios/1", "{}", now - TimeSpan.FromDays(2)));

            // One hour old: inside the window, and must survive.
            db.IdempotencyRecords.Add(new IdempotencyRecord(
                "recent", freshActor, "POST /api/portfolios", new string('b', 64),
                201, "/api/v1/portfolios/2", "{}", now - TimeSpan.FromHours(1)));

            db.ProcessedMessages.Add(new ProcessedMessage(
                oldMessage, "OldHandler", now - TimeSpan.FromDays(2)));
            db.ProcessedMessages.Add(new ProcessedMessage(
                freshMessage, "FreshHandler", now - TimeSpan.FromHours(1)));

            await db.SaveChangesAsync();
        }

        var swept = await SweepWith(harness, clock, options);

        Check.True(swept.Records == 1, $"one stale idempotency record was swept (got {swept.Records})");
        Check.True(swept.Processed == 1, $"one stale inbox record was swept (got {swept.Processed})");

        // Scoped to this test's own rows. The harness is shared, and an earlier suite leaves an
        // inbox record behind - a global count here would be asserting somebody else's data.
        await using (var db = harness.NewContext())
        {
            var records = await db.IdempotencyRecords.AsNoTracking()
                .Where(r => r.ActorId == oldActor || r.ActorId == freshActor)
                .ToListAsync();

            var processed = await db.ProcessedMessages.AsNoTracking()
                .Where(p => p.MessageId == oldMessage || p.MessageId == freshMessage)
                .ToListAsync();

            Check.True(records.Count == 1 && records[0].Key == "recent",
                "the record inside the retention window was kept, not swept with the rest");
            Check.True(processed.Count == 1 && processed[0].MessageId == freshMessage,
                "and so was the recent inbox record");
        }

        // Nothing left to sweep is not an error, and must not delete what is still in date.
        var second = await SweepWith(harness, clock, options);
        Check.True(second.Records == 0 && second.Processed == 0,
            "a second sweep with nothing stale deletes nothing");

        // Move past the window and the survivors go too, which is what makes this a window
        // rather than a permanent exemption for whatever happened to be recent once.
        clock.Advance(TimeSpan.FromDays(2));
        var later = await SweepWith(harness, clock, options);

        Check.True(later.Records == 1, $"once time passes, the recent record is swept too (got {later.Records})");
        Check.True(later.Processed >= 1,
            "and so is the recent inbox record, along with anything else that has aged out");

        await using (var db = harness.NewContext())
        {
            var mine = await db.ProcessedMessages.AsNoTracking()
                .CountAsync(p => p.MessageId == oldMessage || p.MessageId == freshMessage);

            Check.True(mine == 0, "nothing this test wrote survives once the window has passed");
        }

        Check.Section("Idempotency / expired conversations are swept");

        // Not on the retention window: a conversation carries its own expiry, and the privacy
        // rule is only true if the transcript actually stops existing when the session does.
        ConversationId liveId, deadId;

        await using (var db = harness.NewContext())
        {
            var live = Conversation.Create(
                PortfolioId.New(), ConversationFace.Visitor, "still-open", clock).Value;

            var dead = Conversation.Create(
                PortfolioId.New(), ConversationFace.Visitor, "finished", clock).Value;

            dead.End(clock);   // ends it now, which is what makes it sweepable

            db.Conversations.Add(live);
            db.Conversations.Add(dead);
            await db.SaveChangesAsync();

            liveId = live.Id;
            deadId = dead.Id;
        }

        var conversationSweep = await SweepWith(harness, clock, options);
        Check.True(conversationSweep.Conversations >= 1,
            $"the ended conversation was swept (got {conversationSweep.Conversations})");

        await using (var db = harness.NewContext())
        {
            Check.True(!await db.Conversations.AnyAsync(c => c.Id == deadId),
                "an expired transcript is deleted, not archived");
            Check.True(await db.Conversations.AnyAsync(c => c.Id == liveId),
                "and a session still inside its window is left alone");
        }

        clock.UtcNow = now;
    }

    /// <summary>
    /// Delivered outbox rows are swept; pending and parked ones are not.
    ///
    /// <para>The sweeper cleared idempotency records, inbox rows and expired conversations, and
    /// left the outbox to grow for as long as the system runs. The dispatcher's index keeps the
    /// query fast either way, so this is a disk problem rather than a latency one - which is
    /// exactly the kind that stays invisible until it is urgent.</para>
    ///
    /// <para>The half that matters more is what must survive. A parked message is the alarm: it
    /// stopped retrying and somebody has to look at it. A sweeper that tidied parked rows away
    /// would delete the evidence of the failure it exists to report, and the table would look
    /// healthy for the worst possible reason.</para>
    /// </summary>
    public static async Task Outbox(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Sweeper / delivered outbox rows go, the alarm stays");

        var options = new IdempotencyOptions { OutboxRetention = TimeSpan.FromDays(30) };
        var now = clock.UtcNow;

        await using (var db = harness.NewContext())
        {
            db.Outbox.AddRange(
                Row("OldDelivered", now - TimeSpan.FromDays(40), processedAt: now - TimeSpan.FromDays(40)),
                Row("RecentDelivered", now - TimeSpan.FromDays(2), processedAt: now - TimeSpan.FromDays(2)),
                Row("StillPending", now - TimeSpan.FromDays(60), processedAt: null),
                Row("Parked", now - TimeSpan.FromDays(60), processedAt: null, parkedAt: now - TimeSpan.FromDays(59)));

            await db.SaveChangesAsync();
        }

        var swept = await SweepWith(harness, clock, options);

        Check.True(swept.Delivered == 1, $"one delivered row past the window is swept ({swept.Delivered})");

        await using (var db = harness.NewContext())
        {
            var left = await db.Outbox.Select(m => m.Type).ToListAsync();

            Check.True(!left.Contains("OldDelivered"),
                "the forty-day-old delivered row is gone");
            Check.True(left.Contains("RecentDelivered"),
                "a delivered row inside the window stays - the window is a window, not a broom");
            Check.True(left.Contains("StillPending"),
                "and a pending row stays however old it is: age is not delivery");
            Check.True(left.Contains("Parked"),
                "and the parked row stays, because it is the alarm and not the mess");
        }
    }

    /// <summary>A bare outbox row. The payload is irrelevant here; the timestamps are the test.</summary>
    private static OutboxMessage Row(
        string type, DateTimeOffset occurredAt,
        DateTimeOffset? processedAt, DateTimeOffset? parkedAt = null) =>
        new()
        {
            MessageId = Guid.NewGuid(),
            Type = type,
            Payload = "{}",
            OccurredAt = occurredAt,
            ProcessedAt = processedAt,
            ParkedAt = parkedAt,
        };

    private static async Task<(int Records, int Processed, int Conversations, int Delivered)> SweepWith(
        SqliteHarness harness, FixedClock clock, IdempotencyOptions options)
    {
        await using var db = harness.NewContext();

        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton<IDateTimeProvider>(clock);

        var sweeper = new IdempotencySweeper(
            new SweepScopeFactory(services.BuildServiceProvider()),
            Options.Create(options),
            NullLogger<IdempotencySweeper>.Instance);

        return await sweeper.Sweep(options, default);
    }

    private sealed class SweepScopeFactory : IServiceScopeFactory, IServiceScope
    {
        public SweepScopeFactory(IServiceProvider provider) => ServiceProvider = provider;

        public IServiceProvider ServiceProvider { get; }

        public IServiceScope CreateScope() => this;

        public void Dispose() { }
    }
}
