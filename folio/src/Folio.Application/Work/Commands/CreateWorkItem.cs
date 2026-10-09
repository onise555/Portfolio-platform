using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

/// <summary>
/// Creating work is one command now, where it used to be three.
///
/// <para>The old shape had a create command per kind and a generic base class to share the slug
/// and period handling between them - a fair amount of machinery whose only job was to reach a
/// different factory at the end. With one concrete <see cref="WorkItem"/> there is one factory,
/// and what used to be the kind is now facets, added afterwards by their own command.</para>
///
/// <para>Disciplines are supplied here rather than later because an item has to be filed to be
/// listed at all, and something created without a home tends to stay without one.</para>
/// </summary>
public sealed record CreateWorkItemCommand(
    Guid ActorId, Guid PortfolioId, string Title, string Summary, string Slug,
    DateOnly Start, DateOnly? End, IReadOnlyList<Guid> DisciplineIds) : ICommand<Guid>;

public sealed class CreateWorkItemHandler : ICommandHandler<CreateWorkItemCommand, Guid>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IUnitOfWork _uow;

    public CreateWorkItemHandler(IPortfolioRepository portfolios, IWorkItemRepository work, IUnitOfWork uow)
    {
        _portfolios = portfolios;
        _work = work;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateWorkItemCommand command, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForEditor(_portfolios, command.PortfolioId, command.ActorId, ct);
        if (portfolio.IsFailure) return Result<Guid>.Fail(portfolio.Error);

        var slug = Slug.Create(command.Slug);
        if (slug.IsFailure) return Result<Guid>.Fail(slug.Error);

        if (await _work.SlugExists(portfolio.Value.Id, slug.Value.Value, ct))
            return Result<Guid>.Fail(ApplicationErrors.WorkSlugTaken);

        var period = DateRange.Create(command.Start, command.End);
        if (period.IsFailure) return Result<Guid>.Fail(period.Error);

        // The new item starts in the language the site is written in. The portfolio is already
        // loaded for the ownership check, so this is the whole cost of not assuming English.
        var created = WorkItem.Create(
            portfolio.Value.Id, command.Title, command.Summary, slug.Value, period.Value,
            command.DisciplineIds.Select(id => new DisciplineId(id)).ToList(),
            portfolio.Value.DefaultLocale);
        if (created.IsFailure) return Result<Guid>.Fail(created.Error);

        _work.Add(created.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(created.Value.Id.Value);
    }
}

public sealed record SetWorkItemDisciplinesCommand(
    Guid ActorId, Guid WorkItemId, IReadOnlyList<Guid> DisciplineIds) : ICommand<bool>;

public sealed class SetWorkItemDisciplinesHandler : ICommandHandler<SetWorkItemDisciplinesCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public SetWorkItemDisciplinesHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SetWorkItemDisciplinesCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var filed = loaded.Value.ReplaceDisciplines(
            c.DisciplineIds.Select(id => new DisciplineId(id)).ToList());
        if (filed.IsFailure) return Result<bool>.Fail(filed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
