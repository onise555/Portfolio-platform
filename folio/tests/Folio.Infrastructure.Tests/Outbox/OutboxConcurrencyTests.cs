using System.Collections.Concurrent;
using Folio.Domain.Common;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// Two dispatchers over one outbox table deliver every message exactly once.
///
/// <para>The lease on <see cref="OutboxMessage"/> exists for this and was proved only half way:
/// the earlier test hands one row to an imaginary other instance and checks it is left alone.
/// That shows a claimed row is respected; it does not show the claim is won by one side when
/// both reach for it at once, which is the whole question. The static semaphore in the dispatcher
/// is a promise about one process, so two instances here call the batch directly, the way two
/// replicas would - each with its own context, each with its own connection, both at the same
/// moment, over the same file.</para>
///
/// <para>A file rather than the shared in-memory connection the rest of the suite uses, because
/// one connection cannot be two callers. SQLite serialises the writers; what the test asserts is
/// that the conditional UPDATE which takes the claim is what decides who delivers, so that
/// serialisation is enough.</para>
/// </summary>
public static class OutboxConcurrencyTests
{
    private const int Total = 50;

    public static async Task Run(FixedClock clock)
    {
        Check.Section("Outbox / two dispatchers over one table deliver each message once");

        var file = Path.Combine(Path.GetTempPath(), $"folio-outbox-race-{Guid.NewGuid():N}.db");

        try
        {
            await using (var db = Open(file))
            {
                await db.Database.EnsureCreatedAsync();

                for (var i = 0; i < Total; i++)
                    db.Outbox.Add(new OutboxMessage
                    {
                        Type = "RaceProbe",
                        Payload = "{}",
                        OccurredAt = clock.UtcNow,
                    });

                await db.SaveChangesAsync();
            }

            // Smaller than the backlog, so neither instance can take everything in one claim and
            // the two have to share the table across several rounds.
            var options = new OutboxOptions { BatchSize = 20, MaxAttempts = 3 };

            var ledger = new Ledger();
            var first = new Counting("RaceProbe", ledger);
            var second = new Counting("RaceProbe", ledger);

            var one = Dispatcher(file, clock, options, first);
            var two = Dispatcher(file, clock, options, second);

            // Both at once, every round, until the table drains or patience does. A round in
            // which both claim the same twenty rows is the interesting one: the loser's claim
            // matches nothing and it delivers nothing, which is correct and is what the count
            // below is measuring.
            for (var round = 0; round < 8 && ledger.Deliveries < Total; round++)
                await Task.WhenAll(one.Dispatch(options, default), two.Dispatch(options, default));

            Check.True(ledger.Deliveries == Total,
                ledger.Deliveries == Total
                    ? $"all {Total} messages were delivered"
                    : $"{ledger.Deliveries} deliveries for {Total} messages");

            Check.True(ledger.Duplicates.Count == 0,
                ledger.Duplicates.Count == 0
                    ? "and not one of them twice - the claim is decided by the database, not by "
                      + "whichever instance read first"
                    : $"{ledger.Duplicates.Count} message(s) were delivered by both instances: "
                      + string.Join(", ", ledger.Duplicates.Take(5)));

            Check.True(first.Calls > 0 && second.Calls > 0,
                $"both instances did real work ({first.Calls} and {second.Calls}), so the "
                + "exactly-once above was contested rather than trivially true");

            await using (var db = Open(file))
            {
                var undelivered = await db.Outbox.CountAsync(m => m.ProcessedAt == null);
                var stillClaimed = await db.Outbox.CountAsync(m => m.ClaimedBy != null);
                var inbox = await db.ProcessedMessages.CountAsync();

                Check.True(undelivered == 0, $"every row is marked processed ({undelivered} left)");
                Check.True(stillClaimed == 0,
                    $"and every claim was handed back ({stillClaimed} still held)");
                Check.True(inbox == Total,
                    $"the inbox records one handling per message ({inbox} for {Total})");
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();

            foreach (var leftover in Directory.EnumerateFiles(
                         Path.GetDirectoryName(file)!, Path.GetFileName(file) + "*"))
                try { File.Delete(leftover); } catch (IOException) { /* a temp file is not a finding */ }
        }
    }

    private static FolioDbContext Open(string file) =>
        new(new DbContextOptionsBuilder<FolioDbContext>()
            .UseSqlite($"Data Source={file}")
            .Options);

    /// <summary>
    /// One instance: its own scope per batch, its own context per scope, its own connection
    /// underneath - the shape a second replica actually has.
    /// </summary>
    private static OutboxDispatcher Dispatcher(
        string file, FixedClock clock, OutboxOptions options, IOutboxMessageHandler handler) =>
        new(new FreshScopeFactory(file, clock, handler),
            Options.Create(options),
            NullLogger<OutboxDispatcher>.Instance);

    /// <summary>Who delivered what, shared by both instances so a double delivery is visible.</summary>
    private sealed class Ledger
    {
        private readonly ConcurrentDictionary<Guid, int> _seen = new();
        private int _deliveries;

        public int Deliveries => Volatile.Read(ref _deliveries);

        public IReadOnlyCollection<Guid> Duplicates =>
            _seen.Where(p => p.Value > 1).Select(p => p.Key).ToList();

        public void Record(Guid messageId)
        {
            Interlocked.Increment(ref _deliveries);
            _seen.AddOrUpdate(messageId, 1, (_, n) => n + 1);
        }
    }

    private sealed class Counting : IOutboxMessageHandler
    {
        private readonly Ledger _ledger;
        private int _calls;

        public Counting(string eventType, Ledger ledger)
        {
            EventType = eventType;
            _ledger = ledger;
        }

        public string EventType { get; }

        public int Calls => Volatile.Read(ref _calls);

        public async Task Handle(OutboxMessage message, CancellationToken ct)
        {
            Interlocked.Increment(ref _calls);
            _ledger.Record(message.MessageId);

            // Long enough that the other instance is certainly inside its own batch meanwhile.
            await Task.Delay(2, ct);
        }
    }

    private sealed class FreshScopeFactory : IServiceScopeFactory
    {
        private readonly string _file;
        private readonly FixedClock _clock;
        private readonly IOutboxMessageHandler _handler;

        public FreshScopeFactory(string file, FixedClock clock, IOutboxMessageHandler handler)
        {
            _file = file;
            _clock = clock;
            _handler = handler;
        }

        public IServiceScope CreateScope()
        {
            var services = new ServiceCollection();
            services.AddSingleton(Open(_file));
            services.AddSingleton<IDateTimeProvider>(_clock);
            services.AddSingleton(_handler);

            return new Scope(services.BuildServiceProvider());
        }

        private sealed class Scope : IServiceScope
        {
            private readonly ServiceProvider _provider;

            public Scope(ServiceProvider provider) => _provider = provider;

            public IServiceProvider ServiceProvider => _provider;

            public void Dispose()
            {
                _provider.GetRequiredService<FolioDbContext>().Dispose();
                _provider.Dispose();
            }
        }
    }
}
