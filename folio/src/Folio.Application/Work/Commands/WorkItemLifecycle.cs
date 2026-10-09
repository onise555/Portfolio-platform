using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

public sealed record ReplaceWorkItemBlocksCommand(
    Guid ActorId, Guid WorkItemId, IReadOnlyList<BlockDto> Blocks) : ICommand<int>;

public sealed class ReplaceWorkItemBlocksHandler : ICommandHandler<ReplaceWorkItemBlocksCommand, int>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public ReplaceWorkItemBlocksHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(ReplaceWorkItemBlocksCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<int>.Fail(loaded.Error);

        // By id, so a payload that re-sends the list without styles keeps the design each block
        // already had - the same carry-over a section's layout and motion get, and for the same
        // reason: an edit to a caption is not a request to strip the page.
        var previous = loaded.Value.Blocks.ToDictionary(b => b.Id.Value, b => b.Style);

        var blocks = new List<ContentBlock>(c.Blocks.Count);
        for (var i = 0; i < c.Blocks.Count; i++)
        {
            // Read after the null check, not before it. The carry-over lookup dereferenced the
            // entry to find its id, so a list holding nothing threw here rather than being
            // refused by the mapper a line later.
            var entry = c.Blocks[i];

            var existing = entry?.Id is { } known && previous.TryGetValue(known, out var kept)
                ? kept : null;

            var mapped = BlockMapper.ToDomain(i, entry, existing);
            if (mapped.IsFailure) return Result<int>.Fail(mapped.Error);
            blocks.Add(mapped.Value);
        }

        var replaced = loaded.Value.ReplaceBlocks(blocks);
        if (replaced.IsFailure) return Result<int>.Fail(replaced.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<int>.Ok(blocks.Count);
    }
}

public sealed record PublishWorkItemCommand(Guid ActorId, Guid WorkItemId) : ICommand<bool>;

public sealed class PublishWorkItemHandler : WorkItemCommandHandler<PublishWorkItemCommand>
{
    private readonly IDateTimeProvider _clock;

    public PublishWorkItemHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(work, portfolios, uow) => _clock = clock;

    protected override Guid ActorOf(PublishWorkItemCommand c) => c.ActorId;
    protected override Guid WorkItemOf(PublishWorkItemCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, PublishWorkItemCommand c) => item.Publish(_clock);
}

public sealed record ChangeWorkItemSlugCommand(Guid ActorId, Guid WorkItemId, string Slug) : ICommand<bool>;

public sealed class ChangeWorkItemSlugHandler : ICommandHandler<ChangeWorkItemSlugCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public ChangeWorkItemSlugHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(ChangeWorkItemSlugCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var slug = Slug.Create(c.Slug);
        if (slug.IsFailure) return Result<bool>.Fail(slug.Error);

        if (slug.Value.Value != loaded.Value.Slug.Value
            && await _work.SlugExists(loaded.Value.PortfolioId, slug.Value.Value, ct))
            return Result<bool>.Fail(ApplicationErrors.WorkSlugTaken);

        var changed = loaded.Value.ChangeSlug(slug.Value, _clock);
        if (changed.IsFailure) return Result<bool>.Fail(changed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed record DeleteWorkItemCommand(Guid ActorId, Guid WorkItemId) : ICommand<bool>;

public sealed class DeleteWorkItemHandler : ICommandHandler<DeleteWorkItemCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IBinnedWorkItems _binned;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public DeleteWorkItemHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IBinnedWorkItems binned,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _work = work;
        _portfolios = portfolios;
        _binned = binned;
        _uow = uow;
        _clock = clock;
    }

    /// <summary>
    /// Deleting a live item bins it; deleting a binned one destroys it.
    ///
    /// <para>Two acts on one verb, which is how a bin behaves and why it needs no new route. It
    /// also means the destructive step is something a person asks for twice - and every delete in
    /// this system used to be irreversible, on a button that sits next to the one that edits.</para>
    /// </summary>
    public async Task<Result<bool>> Handle(DeleteWorkItemCommand c, CancellationToken ct)
    {
        // Past the query filter, because the second delete is aimed at something the ordinary
        // reads can no longer see.
        var item = await _binned.GetById(new WorkItemId(c.WorkItemId), ct);
        if (item is null) return Result<bool>.Fail(ApplicationErrors.WorkNotFound);

        var owned = await WorkItemAccess.ForOwner(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (item.DeletedAt is null && owned.IsFailure) return Result<bool>.Fail(owned.Error);

        // Ownership of a binned item is checked through its portfolio, because the item itself is
        // invisible to the read the access helper makes.
        if (item.DeletedAt is not null)
        {
            var owner = await PortfolioAccess.ForOwner(_portfolios, item.PortfolioId.Value, c.ActorId, ct);
            if (owner.IsFailure) return Result<bool>.Fail(owner.Error);
        }

        var portfolio = await _portfolios.GetById(item.PortfolioId, ct);

        if (item.DeletedAt is null)
        {
            // Binned. References are left exactly as they are - a binned item is restorable, and
            // releasing the skill that cites it would make the restore give back a page with its
            // context stripped off. The showcase is the one exception: it is the front page, and
            // a card there that renders nothing is a visible fault rather than a stale pointer.
            if (portfolio is not null && portfolio.Showcase.Contains(item.Id))
            {
                var trimmed = portfolio.SetShowcase(
                    portfolio.Showcase.Where(id => id != item.Id).ToList(), _clock);
                if (trimmed.IsFailure) return Result<bool>.Fail(trimmed.Error);
            }

            var binned = item.Bin(_clock);
            if (binned.IsFailure) return Result<bool>.Fail(binned.Error);

            await _uow.SaveChangesAsync(ct);
            return Result<bool>.Ok(true);
        }

        // Destroyed. Now the references go, through the outbox handler this event starts, after
        // the delete has committed - and only now, because until this moment the item could have
        // come back.
        item.MarkDeleted(_clock);

        _work.Remove(item);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>Takes a work item back out of the bin, in whatever state it went in.</summary>
public sealed record RestoreWorkItemCommand(Guid ActorId, Guid WorkItemId) : ICommand<bool>;

public sealed class RestoreWorkItemHandler : ICommandHandler<RestoreWorkItemCommand, bool>
{
    private readonly IBinnedWorkItems _binned;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public RestoreWorkItemHandler(
        IBinnedWorkItems binned, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _binned = binned;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RestoreWorkItemCommand c, CancellationToken ct)
    {
        var item = await _binned.GetById(new WorkItemId(c.WorkItemId), ct);
        if (item is null) return Result<bool>.Fail(ApplicationErrors.WorkNotFound);

        var owner = await PortfolioAccess.ForOwner(_portfolios, item.PortfolioId.Value, c.ActorId, ct);
        if (owner.IsFailure) return Result<bool>.Fail(owner.Error);

        var restored = item.Restore();
        if (restored.IsFailure) return Result<bool>.Fail(restored.Error);

        // Nothing to put back: binning released nothing except the showcase place, which is the
        // owner's arrangement to make again rather than one this restores over the top of them.
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>What is in the bin, so an owner can find what to bring back.</summary>
public sealed record ListBinnedWorkQuery(Guid ActorId, Guid PortfolioId)
    : IQuery<IReadOnlyList<WorkItemSummaryDto>>;

public sealed class ListBinnedWorkHandler
    : IQueryHandler<ListBinnedWorkQuery, IReadOnlyList<WorkItemSummaryDto>>
{
    private readonly IBinnedWorkItems _binned;
    private readonly IPortfolioRepository _portfolios;

    public ListBinnedWorkHandler(IBinnedWorkItems binned, IPortfolioRepository portfolios)
    {
        _binned = binned;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<WorkItemSummaryDto>>> Handle(
        ListBinnedWorkQuery q, CancellationToken ct)
    {
        var owner = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (owner.IsFailure) return Result<IReadOnlyList<WorkItemSummaryDto>>.Fail(owner.Error);

        var items = await _binned.ListForPortfolio(owner.Value.Id, ct);

        return Result<IReadOnlyList<WorkItemSummaryDto>>.Ok(
            items.Select(w => WorkItemProjection.ToSummary(w)).ToList());
    }
}
