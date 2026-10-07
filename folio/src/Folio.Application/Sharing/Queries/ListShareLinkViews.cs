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
    private readonly IWorkItemRepository _work;

    public ListShareLinkViewsHandler(IShareLinkRepository links, IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _links = links;
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<IReadOnlyList<ShareLinkViewDto>>> Handle(ListShareLinkViewsQuery q, CancellationToken ct)
    {
        var link = await _links.GetById(new ShareLinkId(q.ShareLinkId), ct);
        if (link is null) return Result<IReadOnlyList<ShareLinkViewDto>>.Fail(ApplicationErrors.ShareLinkNotFound);

        var portfolio = await PortfolioAccess.ForOwner(_portfolios, link.PortfolioId.Value, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<ShareLinkViewDto>>.Fail(portfolio.Error);

        var take = Math.Clamp(q.Take, 1, MaxTake);
        var views = await _links.ListViews(link.Id, take, ct);

        // Titles by slug, read once for the list and only when a piece was read through the link.
        var titles = views.Any(v => v.WorkSlug is not null)
            ? (await _work.ListAll(link.PortfolioId, publishedOnly: false, ct))
                .ToDictionary(w => w.Slug.Value, w => w.Title, StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);

        return Result<IReadOnlyList<ShareLinkViewDto>>.Ok(views
            .Select(v => new ShareLinkViewDto(v.OpenedAt, v.Lens.ToString(), v.Country, v.ReferrerHost, v.WorkSlug,
                v.WorkSlug is { } slug ? titles.GetValueOrDefault(slug) : null))
            .ToList());
    }
}
