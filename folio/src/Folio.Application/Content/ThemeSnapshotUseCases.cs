using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Content;
using Folio.Domain.Presentation;

namespace Folio.Application.Content;

/// <summary>
/// The history of a theme, and putting one back.
///
/// <para>BUILD-PLAN L8. A work item's rollback undoes one page and a portfolio's undoes one
/// site's content; a theme's undoes the look of every page at once, which is why the plan
/// singles it out — "a bad palette changes the whole site". It was the one target with no
/// history: the portfolio snapshot deliberately excludes the theme, and nothing else covered it.
/// </para>
///
/// <para>Ownership is checked through the portfolio, because a theme is not owned separately from
/// the portfolio it dresses. That is the same rule <c>GetThemeQuery</c> settled on, and reusing
/// it means the two cannot disagree about who may look.</para>
/// </summary>
public sealed record ListThemeSnapshotsQuery(Guid ActorId, Guid ThemeId)
    : IQuery<IReadOnlyList<ContentSnapshotDto>>;

public sealed record RollbackThemeCommand(Guid ActorId, Guid ThemeId, Guid SnapshotId)
    : ICommand<bool>;

public sealed class ListThemeSnapshotsHandler
    : IQueryHandler<ListThemeSnapshotsQuery, IReadOnlyList<ContentSnapshotDto>>
{
    private readonly IContentSnapshotRepository _snapshots;
    private readonly IPresentationProfileRepository _themes;
    private readonly IPortfolioRepository _portfolios;

    public ListThemeSnapshotsHandler(
        IContentSnapshotRepository snapshots, IPresentationProfileRepository themes,
        IPortfolioRepository portfolios)
    {
        _snapshots = snapshots;
        _themes = themes;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<ContentSnapshotDto>>> Handle(
        ListThemeSnapshotsQuery q, CancellationToken ct)
    {
        var theme = await _themes.GetById(new PresentationProfileId(q.ThemeId), ct);
        if (theme is null) return Result<IReadOnlyList<ContentSnapshotDto>>.Fail(ApplicationErrors.ThemeNotFound);

        var portfolio = await PortfolioAccess.ForOwner(_portfolios, theme.PortfolioId.Value, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<ContentSnapshotDto>>.Fail(ApplicationErrors.ThemeNotFound);

        var history = await _snapshots.ForProfile(theme.Id, ct);

        return Result<IReadOnlyList<ContentSnapshotDto>>.Ok(history
            .Select(s => new ContentSnapshotDto(
                s.Id.Value, s.Revision, s.Label, s.CreatedAt, s.Author.Value, s.Payload.Length))
            .ToList());
    }
}

public sealed class RollbackThemeHandler : ICommandHandler<RollbackThemeCommand, bool>
{
    private readonly IContentSnapshotRepository _snapshots;
    private readonly IPresentationProfileRepository _themes;
    private readonly IPortfolioRepository _portfolios;
    private readonly IThemeContentRestorer _restorer;
    private readonly IUnitOfWork _uow;

    public RollbackThemeHandler(
        IContentSnapshotRepository snapshots, IPresentationProfileRepository themes,
        IPortfolioRepository portfolios, IThemeContentRestorer restorer, IUnitOfWork uow)
    {
        _snapshots = snapshots;
        _themes = themes;
        _portfolios = portfolios;
        _restorer = restorer;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RollbackThemeCommand c, CancellationToken ct)
    {
        var theme = await _themes.GetById(new PresentationProfileId(c.ThemeId), ct);
        if (theme is null) return Result<bool>.Fail(ApplicationErrors.ThemeNotFound);

        var portfolio = await PortfolioAccess.ForOwner(_portfolios, theme.PortfolioId.Value, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<bool>.Fail(ApplicationErrors.ThemeNotFound);

        var snapshot = await _snapshots.GetById(new SnapshotId(c.SnapshotId), ct);
        if (snapshot is null) return Result<bool>.Fail(ApplicationErrors.SnapshotNotFound);

        // The same guard the other two rollbacks carry, and for the same reason: an owner with
        // two themes could otherwise restore one onto the other, and both ownership checks would
        // pass while the result belonged to neither revision.
        if (snapshot.Profile != theme.Id)
            return Result<bool>.Fail(new Error("snapshot.wrong_target",
                "This revision belongs to a different theme."));

        var restored = _restorer.Restore(theme, snapshot.Payload);
        if (restored.IsFailure) return Result<bool>.Fail(restored.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
