using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Common;

public static class WorkItemAccess
{
    public static async Task<Result<WorkItem>> ForOwner(
        IWorkItemRepository work, IPortfolioRepository portfolios,
        Guid workItemId, Guid actorId, CancellationToken ct)
    {
        var item = await work.GetById(new WorkItemId(workItemId), ct);
        if (item is null) return Result<WorkItem>.Fail(ApplicationErrors.WorkNotFound);

        var portfolio = await portfolios.GetById(item.PortfolioId, ct);
        if (portfolio is null) return Result<WorkItem>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != actorId) return Result<WorkItem>.Fail(ApplicationErrors.PortfolioForbidden);

        return Result<WorkItem>.Ok(item);
    }

    /// <summary>A piece to read, for its portfolio's owner or someone who helps on it.</summary>
    public static async Task<Result<WorkItem>> ForReader(
        IWorkItemRepository work, IPortfolioRepository portfolios,
        Guid workItemId, Guid actorId, CancellationToken ct)
    {
        var item = await work.GetById(new WorkItemId(workItemId), ct);
        if (item is null) return Result<WorkItem>.Fail(ApplicationErrors.WorkNotFound);

        var portfolio = await portfolios.GetById(item.PortfolioId, ct);
        if (portfolio is null) return Result<WorkItem>.Fail(ApplicationErrors.PortfolioNotFound);
        if (!PortfolioAccess.MayEdit(portfolio, actorId)) return Result<WorkItem>.Fail(ApplicationErrors.PortfolioForbidden);

        return Result<WorkItem>.Ok(item);
    }

    /// <summary>
    /// A piece to change, for its owner whatever its state, and for someone who helps only while
    /// it is a draft (docs/ROLES.md): what is published is changed by the owner.
    /// </summary>
    public static async Task<Result<WorkItem>> ForDraftEditor(
        IWorkItemRepository work, IPortfolioRepository portfolios,
        Guid workItemId, Guid actorId, CancellationToken ct)
    {
        var item = await work.GetById(new WorkItemId(workItemId), ct);
        if (item is null) return Result<WorkItem>.Fail(ApplicationErrors.WorkNotFound);

        var portfolio = await portfolios.GetById(item.PortfolioId, ct);
        if (portfolio is null) return Result<WorkItem>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value == actorId) return Result<WorkItem>.Ok(item);
        if (!portfolio.IsCollaborator(new UserId(actorId))) return Result<WorkItem>.Fail(ApplicationErrors.PortfolioForbidden);
        if (item.State != PublicationState.Draft || item.ScheduledPublishAt is not null)
            return Result<WorkItem>.Fail(ApplicationErrors.WorkDraftsOnly);

        return Result<WorkItem>.Ok(item);
    }
}
