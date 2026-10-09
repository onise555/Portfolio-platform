using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

public sealed record UpdateWorkItemBasicsCommand(
    Guid ActorId, Guid WorkItemId, string Title, string Summary,
    DateOnly Start, DateOnly? End) : ICommand<bool>;

public sealed class UpdateWorkItemBasicsHandler : WorkItemCommandHandler<UpdateWorkItemBasicsCommand>
{
    /// <summary>A collaborator may, on a draft (docs/ROLES.md).</summary>
    protected override bool CollaboratorsMay => true;

    public UpdateWorkItemBasicsHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(work, portfolios, uow) { }

    protected override Guid ActorOf(UpdateWorkItemBasicsCommand c) => c.ActorId;
    protected override Guid WorkItemOf(UpdateWorkItemBasicsCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, UpdateWorkItemBasicsCommand c)
    {
        var basics = item.UpdateBasics(c.Title, c.Summary);
        if (basics.IsFailure) return basics;

        var period = DateRange.Create(c.Start, c.End);
        if (period.IsFailure) return period;

        return item.UpdatePeriod(period.Value);
    }
}

public sealed record UpdateWorkItemSeoCommand(
    Guid ActorId, Guid WorkItemId, string? MetaTitle, string? MetaDescription,
    Guid? OgImageId = null) : ICommand<bool>;

public sealed class UpdateWorkItemSeoHandler : WorkItemCommandHandler<UpdateWorkItemSeoCommand>
{
    /// <summary>A collaborator may, on a draft (docs/ROLES.md).</summary>
    protected override bool CollaboratorsMay => true;

    public UpdateWorkItemSeoHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(work, portfolios, uow) { }

    protected override Guid ActorOf(UpdateWorkItemSeoCommand c) => c.ActorId;
    protected override Guid WorkItemOf(UpdateWorkItemSeoCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, UpdateWorkItemSeoCommand c)
    {
        var seo = SeoMetadata.Create(c.MetaTitle, c.MetaDescription,
            c.OgImageId is { } og ? new MediaId(og) : null);
        return seo.IsFailure ? seo : item.UpdateSeo(seo.Value);
    }
}

public sealed record SetWorkItemCoverCommand(Guid ActorId, Guid WorkItemId, Guid MediaId) : ICommand<bool>;

public sealed class SetWorkItemCoverHandler : WorkItemCommandHandler<SetWorkItemCoverCommand>
{
    /// <summary>A collaborator may, on a draft (docs/ROLES.md).</summary>
    protected override bool CollaboratorsMay => true;

    public SetWorkItemCoverHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(work, portfolios, uow) { }

    protected override Guid ActorOf(SetWorkItemCoverCommand c) => c.ActorId;
    protected override Guid WorkItemOf(SetWorkItemCoverCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, SetWorkItemCoverCommand c)
    {
        item.SetCover(new MediaId(c.MediaId));
        return Result.Ok();
    }
}

public sealed record ReplaceWorkItemTagsCommand(
    Guid ActorId, Guid WorkItemId, IReadOnlyList<Guid> TagIds) : ICommand<bool>;

public sealed class ReplaceWorkItemTagsHandler : WorkItemCommandHandler<ReplaceWorkItemTagsCommand>
{
    /// <summary>A collaborator may, on a draft (docs/ROLES.md).</summary>
    protected override bool CollaboratorsMay => true;

    public ReplaceWorkItemTagsHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(work, portfolios, uow) { }

    protected override Guid ActorOf(ReplaceWorkItemTagsCommand c) => c.ActorId;
    protected override Guid WorkItemOf(ReplaceWorkItemTagsCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, ReplaceWorkItemTagsCommand c) =>
        item.ReplaceTags(c.TagIds.Select(id => new TagId(id)).ToList());
}

public sealed record UnpublishWorkItemCommand(Guid ActorId, Guid WorkItemId) : ICommand<bool>;

public sealed class UnpublishWorkItemHandler : WorkItemCommandHandler<UnpublishWorkItemCommand>
{
    private readonly IDateTimeProvider _clock;

    public UnpublishWorkItemHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(work, portfolios, uow) => _clock = clock;

    protected override Guid ActorOf(UnpublishWorkItemCommand c) => c.ActorId;
    protected override Guid WorkItemOf(UnpublishWorkItemCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, UnpublishWorkItemCommand c) => item.Unpublish(_clock);
}

public sealed record ArchiveWorkItemCommand(Guid ActorId, Guid WorkItemId) : ICommand<bool>;

public sealed class ArchiveWorkItemHandler : WorkItemCommandHandler<ArchiveWorkItemCommand>
{
    private readonly IDateTimeProvider _clock;

    public ArchiveWorkItemHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(work, portfolios, uow) => _clock = clock;

    protected override Guid ActorOf(ArchiveWorkItemCommand c) => c.ActorId;
    protected override Guid WorkItemOf(ArchiveWorkItemCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, ArchiveWorkItemCommand c) => item.Archive(_clock);
}
