using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Visits;

namespace Folio.Application.Visits;

/// <summary>The last <paramref name="Days"/> days, from the rollups. Default thirty, at most a year.</summary>
public sealed record GetVisitSummaryQuery(Guid ActorId, Guid PortfolioId, int? Days) : IQuery<VisitSummaryDto>;

public sealed class GetVisitSummaryHandler : IQueryHandler<GetVisitSummaryQuery, VisitSummaryDto>
{
    public const int DefaultDays = 30;
    public const int MaxDays = 365;

    private readonly IPortfolioRepository _portfolios;
    private readonly IVisitRollupRepository _rollups;
    private readonly IDateTimeProvider _clock;

    public GetVisitSummaryHandler(
        IPortfolioRepository portfolios, IVisitRollupRepository rollups, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _rollups = rollups;
        _clock = clock;
    }

    public async Task<Result<VisitSummaryDto>> Handle(GetVisitSummaryQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<VisitSummaryDto>.Fail(portfolio.Error);

        var days = Math.Clamp(q.Days ?? DefaultDays, 1, MaxDays);
        var to = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var from = to.AddDays(-(days - 1));

        var rollups = await _rollups.ListBetween(portfolio.Value.Id, from, to, ct);

        var visits = rollups.Sum(r => r.Visits);

        // Weighted by the day's page visits, so a quiet day with one long read does not pull the
        // month's average up as much as a busy one would.
        var avgDwell = visits == 0 ? 0 : (int)Math.Round(rollups.Sum(r => (long)r.AvgDwellMs * r.Visits) / (double)visits);

        return Result<VisitSummaryDto>.Ok(new VisitSummaryDto(
            days, from, to,
            visits,
            rollups.Sum(r => r.UniqueSessions),
            rollups.Sum(r => r.CvDownloads),
            avgDwell,
            Merge(rollups.SelectMany(r => r.TopPages)),
            Merge(rollups.SelectMany(r => r.TopReferrers)),
            Merge(rollups.SelectMany(r => r.Countries)),
            rollups.OrderBy(r => r.Date)
                .Select(r => new VisitDayDto(r.Date, r.Visits, r.UniqueSessions, r.CvDownloads, r.AvgDwellMs, r.ComputedAt))
                .ToList()));
    }

    private static IReadOnlyList<RollupEntryDto> Merge(IEnumerable<RollupEntry> entries) =>
        entries.GroupBy(e => e.Key, StringComparer.Ordinal)
            .Select(g => new RollupEntryDto(g.Key, g.Sum(e => e.Count)))
            .OrderByDescending(e => e.Count)
            .ThenBy(e => e.Key, StringComparer.Ordinal)
            .Take(VisitDailyRollup.TopListSize)
            .ToList();
}

/// <summary>The most recent sessions, newest first. Default fifty, at most two hundred.</summary>
public sealed record ListRecentVisitSessionsQuery(Guid ActorId, Guid PortfolioId, int? Take, DateTimeOffset? Before = null)
    : IQuery<IReadOnlyList<VisitSessionDto>>;

public sealed class ListRecentVisitSessionsHandler
    : IQueryHandler<ListRecentVisitSessionsQuery, IReadOnlyList<VisitSessionDto>>
{
    public const int DefaultTake = 50;
    public const int MaxTake = 200;

    private readonly IPortfolioRepository _portfolios;
    private readonly IVisitSessionRepository _sessions;

    public ListRecentVisitSessionsHandler(IPortfolioRepository portfolios, IVisitSessionRepository sessions)
    {
        _portfolios = portfolios;
        _sessions = sessions;
    }

    public async Task<Result<IReadOnlyList<VisitSessionDto>>> Handle(
        ListRecentVisitSessionsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<VisitSessionDto>>.Fail(portfolio.Error);

        var sessions = await _sessions.ListRecent(
            portfolio.Value.Id, Math.Clamp(q.Take ?? DefaultTake, 1, MaxTake), ct, q.Before);

        return Result<IReadOnlyList<VisitSessionDto>>.Ok(sessions.Select(ToDto).ToList());
    }

    public static VisitSessionDto ToDto(VisitSession s) => new(
        s.Id.Value, s.SessionId, s.StartedAt, s.LastSeenAt,
        s.Country, s.Device.ToString(), s.Viewport.ToString(), s.Connection?.ToString(),
        s.ReferrerHost,
        s.Utm is null ? null : new UtmDto(s.Utm.Source, s.Utm.Medium, s.Utm.Campaign),
        s.IsReturning,
        s.Path.Count, s.TotalDwellMs, s.CaseStudiesRead, s.CvDownloaded, s.ChatEngaged,
        s.Score, s.HighIntentRaisedAt,
        s.Path.Select(p => new PageVisitDto(p.Path, p.DwellMs, p.MaxScroll, p.At)).ToList());
}

/// <summary>
/// Whether this actor may open the live stream for this portfolio. The stream itself is not a
/// query - it never ends - so the ownership check is the use case and the endpoint does the
/// streaming once it has answered yes.
/// </summary>
public sealed record OpenVisitStreamQuery(Guid ActorId, Guid PortfolioId) : IQuery<bool>;

public sealed class OpenVisitStreamHandler : IQueryHandler<OpenVisitStreamQuery, bool>
{
    private readonly IPortfolioRepository _portfolios;

    public OpenVisitStreamHandler(IPortfolioRepository portfolios) => _portfolios = portfolios;

    public async Task<Result<bool>> Handle(OpenVisitStreamQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        return portfolio.IsFailure ? Result<bool>.Fail(portfolio.Error) : Result<bool>.Ok(true);
    }
}
