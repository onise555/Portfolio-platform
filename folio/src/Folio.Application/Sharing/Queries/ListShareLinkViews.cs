using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Sharing;

/// <summary>
/// The openings of one link, newest first. Capped rather than paged: a targeted link is sent to
/// one person, and a list past a few hundred rows is a bot, not a recipient.
/// </summary>
public sealed record ListShareLinkViewsQuery(Guid ActorId, Guid ShareLinkId, int Take = 200)
    : IQuery<IReadOnlyList<ShareLinkViewDto>>;

public sealed class ListShareLinkViewsHandler : IQueryHandler<ListShareLinkViewsQuery, IReadOnlyList<ShareLinkViewDto>>
{
    public const int MaxTake = 500;

    private readonly IShareLinkRepository _links;
    private readonly IPortfolioRepository _portfolios;

    public ListShareLinkViewsHandler(IShareLinkRepository links, IPortfolioRepository portfolios)
    {
        _links = links;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<ShareLinkViewDto>>> Handle(ListShareLinkViewsQuery q, CancellationToken ct)
    {
        var link = await _links.GetById(new ShareLinkId(q.ShareLinkId), ct);
        if (link is null) return Result<IReadOnlyList<ShareLinkViewDto>>.Fail(ApplicationErrors.ShareLinkNotFound);

        var portfolio = await PortfolioAccess.ForOwner(_portfolios, link.PortfolioId.Value, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<ShareLinkViewDto>>.Fail(portfolio.Error);

        var take = Math.Clamp(q.Take, 1, MaxTake);
        var views = await _links.ListViews(link.Id, take, ct);
        return Result<IReadOnlyList<ShareLinkViewDto>>.Ok(views
            .Select(v => new ShareLinkViewDto(v.OpenedAt, v.Lens.ToString(), v.Country, v.ReferrerHost, v.WorkSlug))
            .ToList());
    }
}
