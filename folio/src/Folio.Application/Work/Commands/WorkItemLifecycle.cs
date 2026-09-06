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
        var loaded = await WorkItemAccess.ForOwner(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<int>.Fail(loaded.Error);

        var blocks = new List<ContentBlock>(c.Blocks.Count);
        for (var i = 0; i < c.Blocks.Count; i++)
        {
            var mapped = BlockMapper.ToDomain(i, c.Blocks[i]);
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
        var loaded = await WorkItemAccess.ForOwner(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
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
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public DeleteWorkItemHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(DeleteWorkItemCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForOwner(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        // Drop it from the showcase first: a dangling id would render an empty card.
        var portfolio = await _portfolios.GetById(loaded.Value.PortfolioId, ct);
        if (portfolio is not null && portfolio.Showcase.Contains(loaded.Value.Id))
        {
            var trimmed = portfolio.SetShowcase(portfolio.Showcase.Where(id => id != loaded.Value.Id).ToList(), _clock);
            if (trimmed.IsFailure) return Result<bool>.Fail(trimmed.Error);
        }

        // The showcase is trimmed here because it is the one reference this handler can reach
        // without loading anything else. The other two - the evidence behind a skill emphasis and
        // a share link's highlights - are cleaned by the outbox handler this event starts, after
        // the delete has committed.
        loaded.Value.MarkDeleted(_clock);

        _work.Remove(loaded.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
