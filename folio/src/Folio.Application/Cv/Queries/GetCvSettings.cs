using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Cv;

public sealed record GetCvSettingsQuery(Guid ActorId, Guid PortfolioId) : IQuery<CvSettingsDto>;

/// <summary>The owner's view of every lens, defaults filled in, so the screen shows what each CV will do.</summary>
public sealed class GetCvSettingsHandler : IQueryHandler<GetCvSettingsQuery, CvSettingsDto>
{
    private readonly IPortfolioRepository _portfolios;

    public GetCvSettingsHandler(IPortfolioRepository portfolios) => _portfolios = portfolios;

    public async Task<Result<CvSettingsDto>> Handle(GetCvSettingsQuery q, CancellationToken ct)
    {
        var loaded = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (loaded.IsFailure) return Result<CvSettingsDto>.Fail(loaded.Error);

        return Result<CvSettingsDto>.Ok(CvSettingsMapper.ToDto(loaded.Value.CvSettings));
    }
}
