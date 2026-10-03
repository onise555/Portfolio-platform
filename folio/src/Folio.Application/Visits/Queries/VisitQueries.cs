using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Visits;

namespace Folio.Application.Visits;

/// <summary>The most recent sessions, newest first. Default fifty, at most two hundred.</summary>
public sealed record ListRecentVisitSessionsQuery(Guid ActorId, Guid PortfolioId, int? Take)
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
            portfolio.Value.Id, Math.Clamp(q.Take ?? DefaultTake, 1, MaxTake), ct);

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
