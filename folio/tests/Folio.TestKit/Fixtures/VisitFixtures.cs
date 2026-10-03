using Folio.Domain.Common;
using Folio.Domain.Visits;

namespace Folio.TestKit;

/// <summary>A day's rollup with the numbers a test names, built from real sessions so the arithmetic is the domain's.</summary>
public static class VisitFixtures
{
    public static VisitDailyRollup Rollup(
        PortfolioId portfolioId, DateOnly date, int visits, string? referrer = "www.linkedin.com",
        string path = "/work/subtitle-translator", int cvDownloads = 0, IDateTimeProvider? clock = null)
    {
        var at = new DateTimeOffset(date.Year, date.Month, date.Day, 12, 0, 0, TimeSpan.Zero);
        var sessions = new List<VisitSession>();
        for (var i = 0; i < visits; i++)
        {
            var session = VisitSession.Start(portfolioId, $"tab-{date:yyyyMMdd}-{i}", at.AddSeconds(i), "DE",
                DeviceClass.Desktop, ViewportBucket.Wide, null, referrer, null, false).Value;
            var events = i < cvDownloads
                ? new[] { new InteractionEvent(InteractionKind.CvDownloaded, null, null, at.AddSeconds(i + 1)) }
                : Array.Empty<InteractionEvent>();
            session.Record(new[] { PageVisit.Create(path, 20_000, 80, at.AddSeconds(i)).Value }, events,
                EngagementWeights.Default, EngagementWeights.DefaultHighIntentThreshold, clock ?? new FixedClock { UtcNow = at.AddSeconds(i + 2) });
            sessions.Add(session);
        }
        return VisitDailyRollup.Build(portfolioId, date, sessions, at.AddHours(12));
    }
}
