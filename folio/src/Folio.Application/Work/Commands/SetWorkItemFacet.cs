using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Work;

/// <summary>
/// Two commands where there used to be three, and they no longer grow with the model.
///
/// <para>The kind-specific commands - update the software project, update the media production,
/// update the design work - each had to name the type they edited and verify the item really was
/// that type, answering <c>work.wrong_kind</c> when it was not. Seven facets would have meant
/// seven of those, and an eighth facet an eighth command.</para>
///
/// <para>Instead the facet carries its own discriminator, so setting one is one command whatever
/// kind it is, and <c>work.wrong_kind</c> disappears entirely: there is no wrong kind to be. The
/// verification that used to live in the handler now lives in the facet's own factory, which is
/// where the rules already were.</para>
/// </summary>
public sealed record SetWorkItemFacetCommand(Guid ActorId, Guid WorkItemId, FacetDto Facet) : ICommand<bool>;

public sealed class SetWorkItemFacetHandler : ICommandHandler<SetWorkItemFacetCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public SetWorkItemFacetHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SetWorkItemFacetCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var facet = FacetMapper.ToDomain(c.Facet);
        if (facet.IsFailure) return Result<bool>.Fail(facet.Error);

        // Set rather than add: the editor sends a whole facet, and an add would reject the second
        // save of a facet the caller is plainly editing.
        var applied = loaded.Value.SetFacet(facet.Value);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed record RemoveWorkItemFacetCommand(Guid ActorId, Guid WorkItemId, string Kind) : ICommand<bool>;

public sealed class RemoveWorkItemFacetHandler : ICommandHandler<RemoveWorkItemFacetCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public RemoveWorkItemFacetHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RemoveWorkItemFacetCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var kind = Mapping.ToEnum<FacetKind>(c.Kind, "facet.unknown_type");
        if (kind.IsFailure) return Result<bool>.Fail(kind.Error);

        var removed = loaded.Value.RemoveFacet(kind.Value);
        if (removed.IsFailure) return Result<bool>.Fail(removed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
