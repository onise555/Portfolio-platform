using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record WorkItemSlugChanged(WorkItemId WorkItemId, string OldSlug, string NewSlug, DateTimeOffset OccurredAt) : IDomainEvent;
