using Folio.Domain.Common;
using Folio.Domain.Visits;
using Folio.Infrastructure.Visits;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// SPEC 4 against a real database: a batch round-trips through the JSON columns, the second
/// batch lands on the same row, and the table has no column an address could be written into.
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
            Check.True(loaded.HighIntentRaisedAt is null, "and nine is under the default threshold, so no moment is recorded");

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
    }

    private static PageVisit Page(string path, int dwellMs, DateTimeOffset at) => PageVisit.Create(path, dwellMs, 100, at).Value;

    private static InteractionEvent Event(InteractionKind kind, string? subject, DateTimeOffset at, int? value = null) =>
        InteractionEvent.Create(kind, subject, value, at).Value;
}
