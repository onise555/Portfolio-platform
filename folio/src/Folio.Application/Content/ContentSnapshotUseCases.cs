using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Content;

// A snapshot is written by machinery and read by a person. Nothing here creates one: the writer
// is an outbox handler on publication, so what the owner can do is look, name, and go back.

public sealed record ListWorkItemSnapshotsQuery(Guid ActorId, Guid WorkItemId)
    : IQuery<IReadOnlyList<ContentSnapshotDto>>;

/// <summary>Which of the three things a revision copies, as named by the route it came through.</summary>
public enum SnapshotParent { WorkItem, Portfolio, Theme }

/// <summary>
/// Names one revision, reached through the thing it copies. The parent travels with the command
/// because the route names it: a label sent through <c>/work/{a}/revisions/{s}</c> must not land
/// on a revision of another item, even one the same owner holds.
/// </summary>
public sealed record RelabelContentSnapshotCommand(
    Guid ActorId, SnapshotParent Parent, Guid ParentId, Guid SnapshotId, string? Label)
    : ICommand<bool>;

public sealed record RollbackWorkItemCommand(Guid ActorId, Guid WorkItemId, Guid SnapshotId)
    : ICommand<bool>;

public sealed class ListWorkItemSnapshotsHandler
    : IQueryHandler<ListWorkItemSnapshotsQuery, IReadOnlyList<ContentSnapshotDto>>
{
    private readonly IContentSnapshotRepository _snapshots;
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;

    public ListWorkItemSnapshotsHandler(
        IContentSnapshotRepository snapshots, IWorkItemRepository work, IPortfolioRepository portfolios)
    {
        _snapshots = snapshots;
        _work = work;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<ContentSnapshotDto>>> Handle(
        ListWorkItemSnapshotsQuery q, CancellationToken ct)
    {
        var item = await WorkItemAccess.ForOwner(_work, _portfolios, q.WorkItemId, q.ActorId, ct);
        if (item.IsFailure) return Result<IReadOnlyList<ContentSnapshotDto>>.Fail(item.Error);

        var history = await _snapshots.ForWorkItem(item.Value.Id, ct);

        // The payload is not returned. It is the whole item in JSON and nothing renders it; a
        // list of revisions is for choosing one, and choosing is done by date and label.
        return Result<IReadOnlyList<ContentSnapshotDto>>.Ok(history
            .Select(s => new ContentSnapshotDto(
                s.Id.Value, s.Revision, s.Label, s.CreatedAt, s.Author.Value, s.Payload.Length))
            .ToList());
    }
}

public sealed class RelabelContentSnapshotHandler : ICommandHandler<RelabelContentSnapshotCommand, bool>
{
    private readonly IContentSnapshotRepository _snapshots;
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IPresentationProfileRepository _themes;
    private readonly IUnitOfWork _uow;

    public RelabelContentSnapshotHandler(
        IContentSnapshotRepository snapshots, IWorkItemRepository work,
        IPortfolioRepository portfolios, IPresentationProfileRepository themes, IUnitOfWork uow)
    {
        _snapshots = snapshots;
        _work = work;
        _portfolios = portfolios;
        _themes = themes;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RelabelContentSnapshotCommand c, CancellationToken ct)
    {
        var snapshot = await _snapshots.GetById(new SnapshotId(c.SnapshotId), ct);
        if (snapshot is null) return Result<bool>.Fail(ApplicationErrors.SnapshotNotFound);

        // The parent checked is the one the route named, not the one the snapshot points at.
        // Checking the snapshot's own parent let /work/{a}/revisions/{s}/label rename a revision
        // of b, and left a theme's revisions answering not-found to their own owner, because a
        // snapshot of a theme matched neither of the two branches that existed.
        var owned = await BelongsToNamedParent(snapshot, c, ct);
        if (owned.IsFailure) return Result<bool>.Fail(owned.Error);

        // A label is what keeps a revision past the retention window, so naming one is a decision
        // about what survives rather than a note in the margin.
        var relabelled = snapshot.Relabel(c.Label);
        if (relabelled.IsFailure) return Result<bool>.Fail(relabelled.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }

    /// <summary>
    /// The parent is the caller's, and the snapshot is the parent's. A revision of something else
    /// answers not-found rather than the rollbacks' wrong-target: nothing is about to be
    /// overwritten here, and under this route that revision simply is not there.
    /// </summary>
    private async Task<Result> BelongsToNamedParent(
        Domain.Content.ContentSnapshot snapshot, RelabelContentSnapshotCommand c, CancellationToken ct)
    {
        switch (c.Parent)
        {
            case SnapshotParent.WorkItem:
                {
                    var item = await WorkItemAccess.ForOwner(_work, _portfolios, c.ParentId, c.ActorId, ct);
                    if (item.IsFailure) return Result.Fail(item.Error);

                    return snapshot.WorkItem == item.Value.Id
                        ? Result.Ok()
                        : Result.Fail(ApplicationErrors.SnapshotNotFound);
                }

            case SnapshotParent.Portfolio:
                {
                    var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.ParentId, c.ActorId, ct);
                    if (portfolio.IsFailure) return Result.Fail(portfolio.Error);

                    return snapshot.Portfolio == portfolio.Value.Id
                        ? Result.Ok()
                        : Result.Fail(ApplicationErrors.SnapshotNotFound);
                }

            case SnapshotParent.Theme:
                {
                    // The theme rollback's rule, so the two cannot disagree about who may touch a
                    // theme's history: owned through the portfolio it dresses, and anybody else's
                    // answers not-found rather than forbidden, which tells a prober nothing.
                    var theme = await _themes.GetById(new PresentationProfileId(c.ParentId), ct);
                    if (theme is null) return Result.Fail(ApplicationErrors.ThemeNotFound);

                    var portfolio = await PortfolioAccess.ForOwner(_portfolios, theme.PortfolioId.Value, c.ActorId, ct);
                    if (portfolio.IsFailure) return Result.Fail(ApplicationErrors.ThemeNotFound);

                    return snapshot.Profile == theme.Id
                        ? Result.Ok()
                        : Result.Fail(ApplicationErrors.SnapshotNotFound);
                }

            default:
                return Result.Fail(ApplicationErrors.SnapshotNotFound);
        }
    }
}

public sealed class RollbackWorkItemHandler : ICommandHandler<RollbackWorkItemCommand, bool>
{
    private readonly IContentSnapshotRepository _snapshots;
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemContentRestorer _restorer;
    private readonly IUnitOfWork _uow;

    public RollbackWorkItemHandler(
        IContentSnapshotRepository snapshots, IWorkItemRepository work, IPortfolioRepository portfolios,
        IWorkItemContentRestorer restorer, IUnitOfWork uow)
    {
        _snapshots = snapshots;
        _work = work;
        _portfolios = portfolios;
        _restorer = restorer;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RollbackWorkItemCommand c, CancellationToken ct)
    {
        var item = await WorkItemAccess.ForOwner(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (item.IsFailure) return Result<bool>.Fail(item.Error);

        var snapshot = await _snapshots.GetById(new SnapshotId(c.SnapshotId), ct);
        if (snapshot is null) return Result<bool>.Fail(ApplicationErrors.SnapshotNotFound);

        // The snapshot has to belong to the item being rolled back. Without this, a caller who
        // owns two items could restore one on top of the other by pairing the wrong two ids -
        // and both ownership checks would pass.
        if (snapshot.WorkItem != item.Value.Id)
            return Result<bool>.Fail(new Error("snapshot.wrong_target",
                "This revision belongs to a different work item."));

        var restored = _restorer.Restore(item.Value, snapshot.Payload);
        if (restored.IsFailure) return Result<bool>.Fail(restored.Error);

        // No snapshot is written here. Publication is what writes one, and a published item that
        // is rolled back is republished by its owner in the ordinary way - at which point the
        // state it was rolled back from is already in the history, one revision earlier.
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed record ListPortfolioSnapshotsQuery(Guid ActorId, Guid PortfolioId)
    : IQuery<IReadOnlyList<ContentSnapshotDto>>;

public sealed record RollbackPortfolioCommand(Guid ActorId, Guid PortfolioId, Guid SnapshotId)
    : ICommand<bool>;

public sealed class ListPortfolioSnapshotsHandler
    : IQueryHandler<ListPortfolioSnapshotsQuery, IReadOnlyList<ContentSnapshotDto>>
{
    private readonly IContentSnapshotRepository _snapshots;
    private readonly IPortfolioRepository _portfolios;

    public ListPortfolioSnapshotsHandler(
        IContentSnapshotRepository snapshots, IPortfolioRepository portfolios)
    {
        _snapshots = snapshots;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<ContentSnapshotDto>>> Handle(
        ListPortfolioSnapshotsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<ContentSnapshotDto>>.Fail(portfolio.Error);

        var history = await _snapshots.ForPortfolio(portfolio.Value.Id, ct);

        return Result<IReadOnlyList<ContentSnapshotDto>>.Ok(history
            .Select(s => new ContentSnapshotDto(
                s.Id.Value, s.Revision, s.Label, s.CreatedAt, s.Author.Value, s.Payload.Length))
            .ToList());
    }
}

public sealed class RollbackPortfolioHandler : ICommandHandler<RollbackPortfolioCommand, bool>
{
    private readonly IContentSnapshotRepository _snapshots;
    private readonly IPortfolioRepository _portfolios;
    private readonly IPortfolioContentRestorer _restorer;
    private readonly IUnitOfWork _uow;

    public RollbackPortfolioHandler(
        IContentSnapshotRepository snapshots, IPortfolioRepository portfolios,
        IPortfolioContentRestorer restorer, IUnitOfWork uow)
    {
        _snapshots = snapshots;
        _portfolios = portfolios;
        _restorer = restorer;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RollbackPortfolioCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<bool>.Fail(portfolio.Error);

        var snapshot = await _snapshots.GetById(new SnapshotId(c.SnapshotId), ct);
        if (snapshot is null) return Result<bool>.Fail(ApplicationErrors.SnapshotNotFound);

        // Same guard as the work item's, for the same reason: an owner with two portfolios could
        // otherwise restore one onto the other and both ownership checks would pass.
        if (snapshot.Portfolio != portfolio.Value.Id)
            return Result<bool>.Fail(new Error("snapshot.wrong_target",
                "This revision belongs to a different portfolio."));

        var restored = _restorer.Restore(portfolio.Value, snapshot.Payload);
        if (restored.IsFailure) return Result<bool>.Fail(restored.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
