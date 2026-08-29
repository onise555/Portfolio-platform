using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record PortfolioSlugChanged(PortfolioId PortfolioId, string OldSlug, string NewSlug, DateTimeOffset OccurredAt) : IDomainEvent;
