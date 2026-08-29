using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Portfolios;

public sealed record ListPortfoliosQuery(Guid ActorId) : IQuery<IReadOnlyList<PortfolioSummaryDto>>;

public sealed class ListPortfoliosHandler : IQueryHandler<ListPortfoliosQuery, IReadOnlyList<PortfolioSummaryDto>>
{
    private readonly IPortfolioRepository _portfolios;

    public ListPortfoliosHandler(IPortfolioRepository portfolios) => _portfolios = portfolios;

    public async Task<Result<IReadOnlyList<PortfolioSummaryDto>>> Handle(
        ListPortfoliosQuery query, CancellationToken ct)
    {
        var owned = await _portfolios.ListByOwner(new UserId(query.ActorId), ct);
        return Result<IReadOnlyList<PortfolioSummaryDto>>.Ok(
            owned.Select(PortfolioProjection.ToSummary).ToList());
    }
}
