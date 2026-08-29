using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record PortfolioPublished(PortfolioId PortfolioId, string Slug, DateTimeOffset OccurredAt) : IDomainEvent;
