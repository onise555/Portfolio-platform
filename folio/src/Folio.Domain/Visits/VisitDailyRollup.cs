using Folio.Domain.Common;

namespace Folio.Domain.Visits;

/// <summary>One row of a top list: a page, a host or a country, and how often.</summary>
public sealed record RollupEntry(string Key, int Count);

/// <summary>
/// One day of one portfolio, as numbers. SPEC 23: raw events live ninety days and after that only
/// the aggregates remain, so this is the shape the dashboard reads from and the shape that
/// outlives the sessions it was built from.
///
/// <para>Built from sessions by a pure function, so the arithmetic is tested without a database
/// and the job that writes it has nothing to get wrong but the dates. Not an aggregate root: it
/// raises nothing, nobody edits it, and a background job rewriting it every hour has no business
/// in the audit log.</para>
/// </summary>
public sealed class VisitDailyRollup : Entity<VisitRollupId>
{
#pragma warning disable CS8618 // EF Core materialization
    private VisitDailyRollup() { }
#pragma warning restore CS8618

    /// <summary>Enough to show, not enough to enumerate every page a stranger read.</summary>
    public const int TopListSize = 10;

    private VisitDailyRollup(VisitRollupId id, PortfolioId portfolioId, DateOnly date) : base(id)
    {
        PortfolioId = portfolioId;
        Date = date;
        TopPages = Array.Empty<RollupEntry>();
        TopReferrers = Array.Empty<RollupEntry>();
        Countries = Array.Empty<RollupEntry>();
    }

    public PortfolioId PortfolioId { get; private set; }

    /// <summary>The UTC day. Every timestamp here is UTC, so the day boundary is the same one everywhere.</summary>
    public DateOnly Date { get; private set; }

    /// <summary>Page visits that day.</summary>
    public int Visits { get; private set; }

    /// <summary>Sessions that read at least one page that day.</summary>
    public int UniqueSessions { get; private set; }

    public IReadOnlyList<RollupEntry> TopPages { get; private set; }
    public IReadOnlyList<RollupEntry> TopReferrers { get; private set; }
    public IReadOnlyList<RollupEntry> Countries { get; private set; }
    public int CvDownloads { get; private set; }
    public int AvgDwellMs { get; private set; }
    public DateTimeOffset ComputedAt { get; private set; }

    /// <summary>
    /// The day's numbers from the sessions that touched it. A session that spans midnight
    /// contributes each page to the day it was read on, which is why the input is sessions and
    /// the grouping is by page.
    /// </summary>
    public static VisitDailyRollup Build(
        PortfolioId portfolioId, DateOnly date, IReadOnlyList<VisitSession> sessions, DateTimeOffset computedAt)
    {
        var rollup = new VisitDailyRollup(VisitRollupId.New(), portfolioId, date);
        rollup.Fill(date, sessions, computedAt);
        return rollup;
    }

    /// <summary>Recomputed in place, so an existing row keeps its id and the day stays one row.</summary>
    public void Refresh(IReadOnlyList<VisitSession> sessions, DateTimeOffset computedAt) =>
        Fill(Date, sessions, computedAt);

    private void Fill(DateOnly date, IReadOnlyList<VisitSession> sessions, DateTimeOffset computedAt)
    {
        var byDay = sessions
            .Select(s => (Session: s, Pages: s.Path.Where(p => OnDay(p.At, date)).ToList()))
            .Where(x => x.Pages.Count > 0)
            .ToList();

        var pages = byDay.SelectMany(x => x.Pages).ToList();

        Visits = pages.Count;
        UniqueSessions = byDay.Count;
        AvgDwellMs = pages.Count == 0 ? 0 : (int)Math.Round(pages.Average(p => p.DwellMs));

        TopPages = Top(pages.Select(p => p.Path));
        TopReferrers = Top(byDay.Select(x => x.Session.ReferrerHost).Where(h => h is not null)!);
        Countries = Top(byDay.Select(x => x.Session.Country).Where(c => c is not null)!);

        CvDownloads = sessions
            .SelectMany(s => s.Events)
            .Count(e => e.Kind == InteractionKind.CvDownloaded && OnDay(e.At, date));

        ComputedAt = computedAt;
    }

    private static bool OnDay(DateTimeOffset at, DateOnly day) =>
        DateOnly.FromDateTime(at.UtcDateTime) == day;

    private static IReadOnlyList<RollupEntry> Top(IEnumerable<string> keys) =>
        keys.GroupBy(k => k, StringComparer.Ordinal)
            .Select(g => new RollupEntry(g.Key, g.Count()))
            .OrderByDescending(e => e.Count)
            .ThenBy(e => e.Key, StringComparer.Ordinal)
            .Take(TopListSize)
            .ToList();
}
