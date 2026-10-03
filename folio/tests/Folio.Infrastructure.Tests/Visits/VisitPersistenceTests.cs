using Folio.Domain.Common;
using Folio.Domain.Visits;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Visits;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// SPEC 4 and 23 against a real database: a batch round-trips through the JSON columns, a day
/// rolls up to the right numbers, and a session older than the window is gone after the job -
/// but counted before it went.
/// </summary>
public static class VisitPersistenceTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Visits / a batch is stored and read back whole");

        var weights = EngagementWeights.Default;
        const double threshold = EngagementWeights.DefaultHighIntentThreshold;
        var now = clock.UtcNow;

        await using (var db = harness.NewContext())
        {
            var repository = new VisitSessionRepository(db);

            var session = VisitSession.Start(
                portfolioId, "tab-persist", now, "DE", DeviceClass.Phone, ViewportBucket.Compact,
                ConnectionType.Moderate, "www.linkedin.com",
                UtmParams.Create("linkedin", "social", "autumn").Value, isReturning: true).Value;

            Check.Ok(session.Record(
                    new[] { Page("/", 10_000, now), Page("/work/ledger", 50_000, now.AddSeconds(10)) },
                    new[] { Event(InteractionKind.WorkOpened, "ledger", now.AddSeconds(11)), Event(InteractionKind.VideoProgress, "trailer", now.AddSeconds(20), 40) },
                    weights, threshold, clock),
                "a session with two pages and two events");

            repository.Add(session);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var loaded = await new VisitSessionRepository(db).GetBySession(portfolioId, "tab-persist", default);

            Check.True(loaded is not null, "the session is found by (portfolio, session id)");
            Check.True(loaded!.Path.Count == 2 && loaded.Path[1].Path == "/work/ledger" && loaded.Path[1].DwellMs == 50_000,
                "the pages came back from the JSON column in order, with their dwell");
            Check.True(loaded.Events.Count == 2 && loaded.Events[1].Kind == InteractionKind.VideoProgress && loaded.Events[1].Value == 40,
                "and so did the events, with their kind and value");
            Check.True(loaded.Utm is { Source: "linkedin", Medium: "social", Campaign: "autumn" }, "the campaign parameters survive");
            Check.True(loaded.Country == "DE" && loaded.Device == DeviceClass.Phone && loaded.Viewport == ViewportBucket.Compact
                       && loaded.Connection == ConnectionType.Moderate && loaded.ReferrerHost == "www.linkedin.com" && loaded.IsReturning,
                "and every bucket is what was written");
            Check.True(loaded.TotalDwellMs == 60_000 && loaded.Score == 1 + 3 + 5,
                $"the score was stored: 1 min + 1 case study (3) + repeat (5) = 9 ({loaded.Score})");

            // The second batch: the upsert half of ingestion, through the same row.
            Check.Ok(loaded.Record(new[] { Page("/method", 5_000, now.AddMinutes(1)) }, Array.Empty<InteractionEvent>(), weights, threshold, clock),
                "a later batch appends to the same session");
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var recent = await new VisitSessionRepository(db).ListRecent(portfolioId, 10, default);
            var again = recent.Single(s => s.SessionId == "tab-persist");

            Check.True(again.Path.Count == 3, "and the appended page is there on the next read");
            Check.True(await db.VisitSessions.CountAsync(s => s.PortfolioId == portfolioId && s.SessionId == "tab-persist") == 1,
                "one row per tab, not one per batch");
        }

        var stored = await harness.ScalarAsync("SELECT PathJson FROM VisitSessions WHERE SessionId = 'tab-persist'");
        Check.True(stored is not null && stored.Contains("/work/ledger", StringComparison.Ordinal),
            "the path is JSON on the row, as blocks and turns are");

        var columns = await harness.ScalarAsync("SELECT group_concat(name, ',') FROM pragma_table_info('VisitSessions')");
        Check.True(columns is not null
                   && !columns.Contains("Ip", StringComparison.Ordinal)
                   && !columns.Contains("Address", StringComparison.OrdinalIgnoreCase)
                   && !columns.Contains("Agent", StringComparison.OrdinalIgnoreCase),
            $"and the table has no column an address could be written into ({columns})");

        Check.Section("Visits / a day's rollup carries the right counts");

        // A portfolio of its own, so the arithmetic is not disturbed by the session above.
        var counted = PortfolioId.New();
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        await using (var db = harness.NewContext())
        {
            var a = Session(counted, "a", now, "DE", "www.linkedin.com");
            a.Record(new[] { Page("/", 10_000, now), Page("/work/ledger", 30_000, now.AddMinutes(1)) },
                new[] { Event(InteractionKind.CvDownloaded, null, now.AddMinutes(2)) }, weights, threshold, clock);

            var b = Session(counted, "b", now, "GE", "t.co");
            b.Record(new[] { Page("/work/ledger", 20_000, now.AddMinutes(5)) }, Array.Empty<InteractionEvent>(), weights, threshold, clock);

            // Ninety-one days old: past the window. It is rolled up and then removed.
            var ago = now.AddDays(-91);
            var old = Session(counted, "old", ago, "US", null);
            old.Record(new[] { Page("/", 40_000, ago), Page("/cv", 1_000, ago.AddMinutes(1)) },
                new[] { Event(InteractionKind.CvDownloaded, null, ago.AddMinutes(1)) },
                weights, threshold, new FixedClock { UtcNow = ago.AddMinutes(1) });

            // Eighty-nine days old: inside the window, and stays.
            var recent = now.AddDays(-89);
            var kept = Session(counted, "kept", recent, "FR", null);
            kept.Record(new[] { Page("/", 1_000, recent) }, Array.Empty<InteractionEvent>(), weights, threshold, new FixedClock { UtcNow = recent });

            db.VisitSessions.AddRange(a, b, old, kept);
            await db.SaveChangesAsync();
        }

        var report = await RunJob(harness, clock, new VisitOptions { RetentionDays = 90 });

        Check.True(report.Rollups >= 3, $"the pass recomputed every day the sessions touched ({report.Rollups})");

        await using (var db = harness.NewContext())
        {
            var day = await db.VisitDailyRollups.SingleOrDefaultAsync(r => r.PortfolioId == counted && r.Date == today);

            Check.True(day is not null, "today has a rollup");
            Check.True(day!.Visits == 3 && day.UniqueSessions == 2,
                $"three page visits over two sessions ({day.Visits} / {day.UniqueSessions})");
            Check.True(day.CvDownloads == 1 && day.AvgDwellMs == 20_000,
                $"one CV download; the average dwell is (10+30+20)/3 s ({day.CvDownloads}, {day.AvgDwellMs})");
            Check.True(day.TopPages[0] == new RollupEntry("/work/ledger", 2),
                "the ledger case study was the day's top page");
            Check.True(day.TopReferrers.Count == 2 && day.Countries.Count == 2,
                "two referring hosts and two countries, each a count and nothing more");

            var oldDay = await db.VisitDailyRollups.SingleOrDefaultAsync(
                r => r.PortfolioId == counted && r.Date == DateOnly.FromDateTime(now.AddDays(-91).UtcDateTime));

            Check.True(oldDay is { Visits: 2, CvDownloads: 1 },
                "the day ninety-one days ago was rolled up before its session was forgotten");
        }

        Check.Section("Visits / raw sessions past ninety days are gone after the job");

        Check.True(report.Deleted == 1, $"the pass removed exactly one session ({report.Deleted})");

        await using (var db = harness.NewContext())
        {
            var ids = await db.VisitSessions.Where(s => s.PortfolioId == counted).Select(s => s.SessionId).ToListAsync();

            Check.True(!ids.Contains("old"), "the ninety-one-day-old session is gone");
            Check.True(ids.Contains("kept"), "the eighty-nine-day-old one is still there");
            Check.True(ids.Contains("a") && ids.Contains("b"), "and so are today's");
        }

        // The pass is repeatable: a second run changes no counts and makes no second row.
        var second = await RunJob(harness, clock, new VisitOptions { RetentionDays = 90 });

        await using (var db = harness.NewContext())
        {
            var rows = await db.VisitDailyRollups.CountAsync(r => r.PortfolioId == counted && r.Date == today);
            Check.True(rows == 1, $"a second pass refreshes today's row rather than adding one ({rows})");
            Check.True(second.Deleted == 0, "and finds nothing more to forget");
        }

        // The window is configuration: at one day, the eighty-nine-day-old session goes too.
        var tight = await RunJob(harness, clock, new VisitOptions { RetentionDays = 1 });

        await using (var db = harness.NewContext())
        {
            Check.True(tight.Deleted == 1
                       && !await db.VisitSessions.AnyAsync(s => s.PortfolioId == counted && s.SessionId == "kept"),
                "Visits:RetentionDays decides the window");
            Check.True(await db.VisitDailyRollups.AnyAsync(
                    r => r.PortfolioId == counted && r.Date == DateOnly.FromDateTime(now.AddDays(-89).UtcDateTime)),
                "and its day's rollup outlives it, which is what SPEC 23 means by 'only the aggregates'");
        }
    }

    private static async Task<VisitRollupJob.Report> RunJob(SqliteHarness harness, FixedClock clock, VisitOptions options)
    {
        await using var db = harness.NewContext();

        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton<IDateTimeProvider>(clock);

        var job = new VisitRollupJob(
            new SingleScope(services.BuildServiceProvider()),
            Options.Create(options),
            NullLogger<VisitRollupJob>.Instance);

        return await job.RunOnce(default);
    }

    private static VisitSession Session(PortfolioId portfolio, string id, DateTimeOffset at, string? country, string? host) =>
        VisitSession.Start(portfolio, id, at, country, DeviceClass.Desktop, ViewportBucket.Wide, null, host, null, false).Value;

    private static PageVisit Page(string path, int dwellMs, DateTimeOffset at) => PageVisit.Create(path, dwellMs, 100, at).Value;

    private static InteractionEvent Event(InteractionKind kind, string? subject, DateTimeOffset at, int? value = null) =>
        InteractionEvent.Create(kind, subject, value, at).Value;

    private sealed class SingleScope : IServiceScopeFactory, IServiceScope
    {
        public SingleScope(IServiceProvider provider) => ServiceProvider = provider;

        public IServiceProvider ServiceProvider { get; }

        public IServiceScope CreateScope() => this;

        public void Dispose() { }
    }
}
