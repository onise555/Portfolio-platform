using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

/// <summary>
/// A draft handed over: "ready for the owner to publish" (docs/ROLES.md). Someone who helps on the
/// portfolio says it when their draft is done - they cannot publish it themselves - and the owner
/// sees it in Overview's "Needs you". The owner may say it too, as a note to themselves.
/// </summary>
public sealed record MarkWorkItemReadyCommand(Guid ActorId, Guid WorkItemId) : ICommand<bool>;

public sealed class MarkWorkItemReadyHandler : WorkItemCommandHandler<MarkWorkItemReadyCommand>
{
    private readonly IDateTimeProvider _clock;

    public MarkWorkItemReadyHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(work, portfolios, uow) => _clock = clock;

    /// <summary>A collaborator may, on a draft (docs/ROLES.md).</summary>
    protected override bool CollaboratorsMay => true;

    protected override Guid ActorOf(MarkWorkItemReadyCommand c) => c.ActorId;
    protected override Guid WorkItemOf(MarkWorkItemReadyCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, MarkWorkItemReadyCommand c) =>
        item.MarkReady(new UserId(c.ActorId), _clock);
}

/// <summary>
/// The hand-over taken back: the owner sends the draft back for more work, or whoever marked it
/// takes the mark off. Silent when there was none - the caller wanted it gone.
/// </summary>
public sealed record ClearWorkItemReadyCommand(Guid ActorId, Guid WorkItemId) : ICommand<bool>;

public sealed class ClearWorkItemReadyHandler : WorkItemCommandHandler<ClearWorkItemReadyCommand>
{
    public ClearWorkItemReadyHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(work, portfolios, uow) { }

    /// <summary>A collaborator may, on a draft (docs/ROLES.md).</summary>
    protected override bool CollaboratorsMay => true;

    protected override Guid ActorOf(ClearWorkItemReadyCommand c) => c.ActorId;
    protected override Guid WorkItemOf(ClearWorkItemReadyCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, ClearWorkItemReadyCommand c) => item.ClearReady();
}
