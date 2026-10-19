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

/// <summary>
/// A work item was deleted outright.
///
/// <para>The event system covered creation and publication and nothing else, and every integrity
/// risk in this model lives on the other side of that gap. A work item's id is held in three JSON
/// collections - the portfolio's showcase, the evidence behind a skill emphasis, and a share
/// link's highlights - and JSON is where neither a foreign key nor the reference guard can see.
/// The delete handler trimmed the showcase because somebody remembered to; nothing trimmed the
/// other two, so a skill went on claiming evidence that no longer existed and a share link went
/// on highlighting a page that returned nothing.</para>
///
/// <para>Raised rather than cleaned inline for the same reason the cache eviction is: the work
/// belongs after the commit, it must survive a failure without holding up the delete, and
/// at-least-once with an idempotent handler is the shape this system already runs.</para>
/// </summary>
/// <param name="OgImage">The picture its links were shared with, as it stood when it went: the card
/// drawn for it, if it was drawn, goes with it (WorkItemDeletedCardCleanup). Null in messages written
/// before it was carried.</param>
public sealed record WorkItemDeleted(
    WorkItemId WorkItemId, PortfolioId PortfolioId, DateTimeOffset OccurredAt, MediaId? OgImage = null) : IDomainEvent;
