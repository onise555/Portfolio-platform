using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Sharing;

public sealed record GetShareLinkQuery(Guid ActorId, Guid ShareLinkId) : IQuery<ShareLinkDto>;

public sealed class GetShareLinkHandler : IQueryHandler<GetShareLinkQuery, ShareLinkDto>
{
    private readonly IShareLinkRepository _links;
    private readonly IPortfolioRepository _portfolios;
    private readonly IDateTimeProvider _clock;

    public GetShareLinkHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios, IDateTimeProvider clock)
    {
        _links = links;
        _portfolios = portfolios;
        _clock = clock;
    }

    public async Task<Result<ShareLinkDto>> Handle(GetShareLinkQuery q, CancellationToken ct)
    {
        var link = await _links.GetById(new ShareLinkId(q.ShareLinkId), ct);
        if (link is null) return Result<ShareLinkDto>.Fail(ApplicationErrors.ShareLinkNotFound);

        var portfolio = await PortfolioAccess.ForOwner(_portfolios, link.PortfolioId.Value, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<ShareLinkDto>.Fail(portfolio.Error);

        return Result<ShareLinkDto>.Ok(EngagementProjection.ToDto(link, link.IsActive(_clock)));
    }
}
