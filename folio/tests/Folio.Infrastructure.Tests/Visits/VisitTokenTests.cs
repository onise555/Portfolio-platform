using Folio.Domain.Common;
using Folio.Domain.Visits;
using Folio.Infrastructure.Visits;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// A shared link's token never stays in the visit data: rows written before it was dropped read
/// without it, the start-up pass writes them back without it, and a second pass has nothing to do.
/// </summary>
public static class VisitTokenTests
{
    public static async Task Run(SqliteHarness harness)
    {
        Check.Section("Visits / a shared link's token is taken out of the stored visits");

        var portfolio = PortfolioId.New();
        var day = new DateTimeOffset(2020, 1, 5, 10, 0, 0, TimeSpan.Zero);
        var session = VisitSession.Start(portfolio, "tab-token-scrub", day, null, DeviceClass.Desktop, ViewportBucket.Wide, null, null, null, false).Value;
        Check.Ok(session.Record(
                new[]
                {
                    PageVisit.Create("/work/scrub-probe-a", 4_000, 100, day).Value,
                    PageVisit.Create("/work/scrub-probe-b", 6_000, 100, day.AddSeconds(5)).Value
                },
                Array.Empty<InteractionEvent>(), EngagementWeights.Default, EngagementWeights.DefaultHighIntentThreshold, new FixedClock { UtcNow = day }),
            "a session with two pages");
        var rollup = VisitDailyRollup.Build(portfolio, DateOnly.FromDateTime(day.UtcDateTime), new[] { session }, day);

        await using (var db = harness.NewContext())
        {
            db.VisitSessions.Add(session);
            db.VisitDailyRollups.Add(rollup);
            await db.SaveChangesAsync();

            // What a row written before the change held: the pages under their tokens.
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE VisitSessions SET PathJson = REPLACE(REPLACE(PathJson, '/work/scrub-probe-a', '/s/SecretTokenA1'), '/work/scrub-probe-b', '/s/SecretTokenB2') WHERE PathJson LIKE '%scrub-probe-a%'");
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE VisitDailyRollups SET TopPagesJson = REPLACE(REPLACE(TopPagesJson, '/work/scrub-probe-a', '/s/SecretTokenA1'), '/work/scrub-probe-b', '/s/SecretTokenB2') WHERE TopPagesJson LIKE '%scrub-probe-a%'");
        }

        await using (var db = harness.NewContext())
        {
            Check.True(await Raw(db, "SELECT PathJson AS Value FROM VisitSessions WHERE PathJson LIKE '%SecretToken%'") == 1
                       && await Raw(db, "SELECT TopPagesJson AS Value FROM VisitDailyRollups WHERE TopPagesJson LIKE '%SecretToken%'") == 1,
                "the old rows hold the tokens on disk");

            var read = await db.VisitSessions.SingleAsync(s => s.SessionId == "tab-token-scrub");
            Check.True(read.Path.All(p => string.Equals(p.Path, PageVisit.SharedLinkPage, StringComparison.Ordinal)), "an old session reads its shared-link pages as /s");
            var readDay = await db.VisitDailyRollups.SingleAsync(r => r.PortfolioId == portfolio);
            Check.True(readDay.TopPages.Count == 1 && readDay.TopPages[0] == new RollupEntry(PageVisit.SharedLinkPage, 2),
                $"and an old day's two token pages read as one /s, counted twice ({string.Join(", ", readDay.TopPages)})");
        }

        await using (var db = harness.NewContext())
        {
            var changed = await VisitTokenScrubber.Scrub(db, default);
            Check.True(changed >= 2, $"the start-up pass rewrites the session and the day ({changed} row(s))");
        }

        await using (var db = harness.NewContext())
        {
            Check.True(await Raw(db, "SELECT PathJson AS Value FROM VisitSessions WHERE PathJson LIKE '%SecretToken%'") == 0
                       && await Raw(db, "SELECT TopPagesJson AS Value FROM VisitDailyRollups WHERE TopPagesJson LIKE '%SecretToken%'") == 0,
                "and no token is left on disk");
            Check.True(await VisitTokenScrubber.Scrub(db, default) == 0, "a second pass finds nothing to do");
            Check.True(!await db.AuditLog.AnyAsync(a => a.EntityType == nameof(VisitSession)),
                "and a visitor's session - analytics, not a change anyone made - writes nothing to the activity log");
        }
    }

    private static async Task<int> Raw(Persistence.FolioDbContext db, string sql) =>
        (await db.Database.SqlQueryRaw<string>(sql).ToListAsync()).Count;
}
