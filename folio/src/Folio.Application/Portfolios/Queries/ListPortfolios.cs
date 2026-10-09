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
        // And the ones the reader helps on, after their own, each saying so (docs/ROLES.md).
        var helped = await _portfolios.ListCollaboratingOn(new UserId(query.ActorId), ct);
        return Result<IReadOnlyList<PortfolioSummaryDto>>.Ok(
            owned.Select(PortfolioProjection.ToSummary)
                .Concat(helped.Select(p => PortfolioProjection.ToSummary(p) with { Role = "Collaborator" }))
                .ToList());
    }
}
