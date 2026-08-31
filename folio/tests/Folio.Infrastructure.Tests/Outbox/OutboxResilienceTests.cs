using Folio.Domain.Common;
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
