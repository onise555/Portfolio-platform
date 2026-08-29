using Folio.Domain.Common;

namespace Folio.Domain.Presentation;

public sealed record PresentationProfileChanged(PresentationProfileId ProfileId, PortfolioId PortfolioId, DateTimeOffset OccurredAt) : IDomainEvent;
