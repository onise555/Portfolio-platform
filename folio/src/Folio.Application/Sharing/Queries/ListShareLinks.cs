using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Sharing;

public sealed record ListShareLinksQuery(Guid ActorId, Guid PortfolioId) : IQuery<IReadOnlyList<ShareLinkDto>>;

public sealed class ListShareLinksHandler : IQueryHandler<ListShareLinksQuery, IReadOnlyList<ShareLinkDto>>
{
    private readonly IShareLinkRepository _links;
    private readonly IPortfolioRepository _portfolios;
    private readonly IDateTimeProvider _clock;

    public ListShareLinksHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios, IDateTimeProvider clock)
    {
        _links = links;
        _portfolios = portfolios;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<ShareLinkDto>>> Handle(ListShareLinksQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<ShareLinkDto>>.Fail(portfolio.Error);

        var links = await _links.ListByPortfolio(portfolio.Value.Id, ct);
        return Result<IReadOnlyList<ShareLinkDto>>.Ok(
            links.Select(l => EngagementProjection.ToDto(l, l.IsActive(_clock)))
                 .OrderByDescending(l => l.CreatedAt)
                 .ToList());
    }
}
