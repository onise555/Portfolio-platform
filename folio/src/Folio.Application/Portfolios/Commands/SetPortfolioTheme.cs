using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Application.Portfolios;

public sealed record SetPortfolioThemeCommand(Guid ActorId, Guid PortfolioId, Guid? ThemeId) : ICommand<bool>;

public sealed class SetPortfolioThemeHandler : ICommandHandler<SetPortfolioThemeCommand, bool>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IPresentationProfileRepository _themes;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public SetPortfolioThemeHandler(
        IPortfolioRepository portfolios, IPresentationProfileRepository themes,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _themes = themes;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(SetPortfolioThemeCommand command, CancellationToken ct)
    {
        var loaded = await PortfolioAccess.ForOwner(_portfolios, command.PortfolioId, command.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        PresentationProfileId? themeId = null;
        if (command.ThemeId is { } id)
        {
            var theme = await _themes.GetById(new PresentationProfileId(id), ct);
            if (theme is null) return Result<bool>.Fail(ApplicationErrors.ThemeNotFound);
            if (theme.PortfolioId != loaded.Value.Id)
                return Result<bool>.Fail(new Error("theme.wrong_portfolio",
                    "This theme belongs to a different portfolio."));
            themeId = theme.Id;
        }

        // null clears the theme, which is meaningful: the built-in default takes over.
        var applied = loaded.Value.SetTheme(themeId, _clock);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
