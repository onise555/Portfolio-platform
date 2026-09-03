using Folio.Domain.Common;

namespace Folio.Domain.Work;

/// <summary>
/// A published work item was unpublished: back to draft, and off every public surface.
/// </summary>
public sealed record WorkItemUnpublished(
    WorkItemId WorkItemId, PortfolioId PortfolioId, string Slug, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// A published work item was archived. A different act from unpublishing - the item is finished
/// rather than being edited - but the same consequence for anything holding a copy of the public
/// answer, which is why both are raised rather than one standing in for the other.
/// </summary>
public sealed record WorkItemArchived(
    WorkItemId WorkItemId, PortfolioId PortfolioId, string Slug, DateTimeOffset OccurredAt) : IDomainEvent;
