using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record PortfolioThemeChanged(PortfolioId PortfolioId, PresentationProfileId? ThemeId, DateTimeOffset OccurredAt) : IDomainEvent;
