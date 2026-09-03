using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Presentation;

/// <summary>
/// One theme, and who is allowed to see it.
///
/// <para>Two things were wrong here at once, in opposite directions. The query took no actor, so
/// any signed-in account could read any theme it could name. And the route requires
/// authentication, while its own summary said <em>"public: the front end needs the tokens to
/// render a published portfolio"</em> - which is true, and meant a visitor could not render one:
/// the public portfolio carries a <c>ThemeId</c> and nothing that resolves it.</para>
///
/// <para>Both close on the same rule. A theme belonging to a <b>published</b> portfolio is public,
/// because the page it dresses is; anything else needs its owner. That is not a compromise between
/// the two readings - it is the sentence both of them were reaching for.</para>
/// </summary>
public sealed record GetThemeQuery(Guid? ActorId, Guid ThemeId) : IQuery<ThemeDto>;

public sealed class GetThemeHandler : IQueryHandler<GetThemeQuery, ThemeDto>
{
    private readonly IPresentationProfileRepository _themes;
    private readonly IPortfolioRepository _portfolios;

    public GetThemeHandler(IPresentationProfileRepository themes, IPortfolioRepository portfolios)
    {
        _themes = themes;
        _portfolios = portfolios;
    }

    public async Task<Result<ThemeDto>> Handle(GetThemeQuery q, CancellationToken ct)
    {
        var theme = await _themes.GetById(new PresentationProfileId(q.ThemeId), ct);
        if (theme is null) return Result<ThemeDto>.Fail(ApplicationErrors.ThemeNotFound);

        var portfolio = await _portfolios.GetById(theme.PortfolioId, ct);
        if (portfolio is null) return Result<ThemeDto>.Fail(ApplicationErrors.ThemeNotFound);

        // Published: the page it dresses is on the open web, so the tokens that draw it are too.
        if (portfolio.State == Domain.Work.PublicationState.Published)
            return Result<ThemeDto>.Ok(EngagementProjection.ToDto(theme));

        // Otherwise it belongs to a draft, and only its owner may look. Not-found rather than
        // forbidden: whether a draft exists is not a stranger's business, signed in or not.
        return q.ActorId is { } actor && portfolio.OwnerId.Value == actor
            ? Result<ThemeDto>.Ok(EngagementProjection.ToDto(theme))
            : Result<ThemeDto>.Fail(ApplicationErrors.ThemeNotFound);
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
