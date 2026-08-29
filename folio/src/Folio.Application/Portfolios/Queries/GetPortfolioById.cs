using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Portfolios;

public sealed record GetPortfolioByIdQuery(Guid ActorId, Guid PortfolioId) : IQuery<PortfolioAdminDto>;

/// <summary>Owner-facing: includes drafts, state and the feedback policy.</summary>
public sealed class GetPortfolioByIdHandler : IQueryHandler<GetPortfolioByIdQuery, PortfolioAdminDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly ITechnologyRepository _technologies;

    public GetPortfolioByIdHandler(IPortfolioRepository portfolios, ITechnologyRepository technologies)
    {
        _portfolios = portfolios;
        _technologies = technologies;
    }

    public async Task<Result<PortfolioAdminDto>> Handle(GetPortfolioByIdQuery query, CancellationToken ct)
    {
        var loaded = await PortfolioAccess.ForOwner(_portfolios, query.PortfolioId, query.ActorId, ct);
        if (loaded.IsFailure) return Result<PortfolioAdminDto>.Fail(loaded.Error);

        var names = await TechnologyNames.For(_technologies, loaded.Value, ct);
        return Result<PortfolioAdminDto>.Ok(PortfolioProjection.ToAdmin(loaded.Value, names));
    }
}
