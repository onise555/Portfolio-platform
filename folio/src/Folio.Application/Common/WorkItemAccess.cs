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
}
