using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record WorkItemPublished(WorkItemId WorkItemId, PortfolioId PortfolioId, string Slug, DateTimeOffset OccurredAt) : IDomainEvent;
