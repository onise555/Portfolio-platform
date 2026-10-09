using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

public sealed record AppendWorkItemBlockCommand(Guid ActorId, Guid WorkItemId, BlockDto Block) : ICommand<int>;

/// <summary>
/// Appends one block instead of resending the whole document. An editor adding a paragraph to
/// a long case study should not have to round-trip every other block to do it.
/// </summary>
public sealed class AppendWorkItemBlockHandler : ICommandHandler<AppendWorkItemBlockCommand, int>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public AppendWorkItemBlockHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(AppendWorkItemBlockCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<int>.Fail(loaded.Error);

        var item = loaded.Value;

        // The order is the current count: the domain rejects anything else, which is what keeps
        // the block list contiguous no matter how many clients are appending.
        var block = BlockMapper.ToDomain(item.Blocks.Count, c.Block);
        if (block.IsFailure) return Result<int>.Fail(block.Error);

        var added = item.AddBlock(block.Value);
        if (added.IsFailure) return Result<int>.Fail(added.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<int>.Ok(item.Blocks.Count);
    }
}

public sealed record SetWorkItemLayoutCommand(Guid ActorId, Guid WorkItemId, LayoutSpecDto? Layout)
    : ICommand<bool>;

/// <summary>
/// The third layer of the Preset -> Composition -> Code stack: per-item layout overrides.
/// null clears the override and the preset takes over again.
/// </summary>
public sealed class SetWorkItemLayoutHandler : WorkItemCommandHandler<SetWorkItemLayoutCommand>
{
    /// <summary>A collaborator may, on a draft (docs/ROLES.md).</summary>
    protected override bool CollaboratorsMay => true;

    public SetWorkItemLayoutHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(work, portfolios, uow) { }

    protected override Guid ActorOf(SetWorkItemLayoutCommand c) => c.ActorId;
    protected override Guid WorkItemOf(SetWorkItemLayoutCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, SetWorkItemLayoutCommand c)
    {
        if (c.Layout is null) return item.SetCustomLayout(null);

        var layout = CompositionMapper.ToDomain(c.Layout);
        return layout.IsFailure ? layout : item.SetCustomLayout(layout.Value);
    }
}

public sealed record RemoveWorkItemBlockCommand(Guid ActorId, Guid WorkItemId, Guid BlockId) : ICommand<int>;

/// <summary>
/// Deletes one block instead of re-sending the document without it. The counterpart of
/// AppendWorkItemBlock, and the reason an editor can be built without optimistic array surgery.
/// </summary>
public sealed class RemoveWorkItemBlockHandler : ICommandHandler<RemoveWorkItemBlockCommand, int>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public RemoveWorkItemBlockHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(RemoveWorkItemBlockCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<int>.Fail(loaded.Error);

        var removed = loaded.Value.RemoveBlock(new BlockId(c.BlockId));
        if (removed.IsFailure) return Result<int>.Fail(removed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<int>.Ok(loaded.Value.Blocks.Count);
    }
}
