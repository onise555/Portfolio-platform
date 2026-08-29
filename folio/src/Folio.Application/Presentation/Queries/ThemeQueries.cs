using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Presentation;

public sealed record GetThemeQuery(Guid ThemeId) : IQuery<ThemeDto>;

public sealed class GetThemeHandler : IQueryHandler<GetThemeQuery, ThemeDto>
{
    private readonly IPresentationProfileRepository _themes;

    public GetThemeHandler(IPresentationProfileRepository themes) => _themes = themes;

    public async Task<Result<ThemeDto>> Handle(GetThemeQuery q, CancellationToken ct)
    {
        var theme = await _themes.GetById(new PresentationProfileId(q.ThemeId), ct);
        return theme is null
            ? Result<ThemeDto>.Fail(ApplicationErrors.ThemeNotFound)
            : Result<ThemeDto>.Ok(EngagementProjection.ToDto(theme));
    }
}

public sealed record ListThemesQuery(Guid ActorId, Guid PortfolioId) : IQuery<IReadOnlyList<ThemeDto>>;

public sealed class ListThemesHandler : IQueryHandler<ListThemesQuery, IReadOnlyList<ThemeDto>>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IPresentationProfileRepository _themes;

    public ListThemesHandler(IPortfolioRepository portfolios, IPresentationProfileRepository themes)
    {
        _portfolios = portfolios;
        _themes = themes;
    }

    public async Task<Result<IReadOnlyList<ThemeDto>>> Handle(ListThemesQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<ThemeDto>>.Fail(portfolio.Error);

        var themes = await _themes.ListByPortfolio(portfolio.Value.Id, ct);
        return Result<IReadOnlyList<ThemeDto>>.Ok(themes.Select(EngagementProjection.ToDto).ToList());
    }
}
