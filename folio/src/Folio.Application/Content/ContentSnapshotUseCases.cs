using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Content;

// A snapshot is written by machinery and read by a person. Nothing here creates one: the writer
// is an outbox handler on publication, so what the owner can do is look, name, and go back.

public sealed record ListWorkItemSnapshotsQuery(Guid ActorId, Guid WorkItemId)
    : IQuery<IReadOnlyList<ContentSnapshotDto>>;

public sealed record RelabelContentSnapshotCommand(Guid ActorId, Guid SnapshotId, string? Label)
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
    private readonly IUnitOfWork _uow;

    public RelabelContentSnapshotHandler(
        IContentSnapshotRepository snapshots, IWorkItemRepository work,
        IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _snapshots = snapshots;
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RelabelContentSnapshotCommand c, CancellationToken ct)
    {
        var snapshot = await _snapshots.GetById(new SnapshotId(c.SnapshotId), ct);
        if (snapshot is null) return Result<bool>.Fail(ApplicationErrors.SnapshotNotFound);
        if (snapshot.WorkItem is not { } workItemId) return Result<bool>.Fail(ApplicationErrors.SnapshotNotFound);

        var item = await WorkItemAccess.ForOwner(_work, _portfolios, workItemId.Value, c.ActorId, ct);
        if (item.IsFailure) return Result<bool>.Fail(item.Error);

        // A label is what keeps a revision past the retention window, so naming one is a decision
        // about what survives rather than a note in the margin.
        var relabelled = snapshot.Relabel(c.Label);
        if (relabelled.IsFailure) return Result<bool>.Fail(relabelled.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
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
