using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Common;

/// <summary>Load the work item, verify its portfolio's owner, apply, save.</summary>
public abstract class WorkItemCommandHandler<TCommand> : ICommandHandler<TCommand, bool>
    where TCommand : ICommand<bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    protected WorkItemCommandHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    protected abstract Guid ActorOf(TCommand command);

    protected abstract Guid WorkItemOf(TCommand command);

    protected abstract Result Apply(WorkItem item, TCommand command);

    /// <summary>
    /// Whether someone who helps on the portfolio may run this on a draft (docs/ROLES.md). False
    /// unless a use case says otherwise - and RoleRules holds every one that does to that table.
    /// </summary>
    protected virtual bool CollaboratorsMay => false;

    public async Task<Result<bool>> Handle(TCommand command, CancellationToken ct)
    {
        var loaded = CollaboratorsMay
            ? await WorkItemAccess.ForDraftEditor(_work, _portfolios, WorkItemOf(command), ActorOf(command), ct)
            : await WorkItemAccess.ForOwner(_work, _portfolios, WorkItemOf(command), ActorOf(command), ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var applied = Apply(loaded.Value, command);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
