using Folio.Domain.Common;

namespace Folio.Domain.Sharing;

public sealed record ShareLinkOpened(ShareLinkId ShareLinkId, PortfolioId PortfolioId, DateTimeOffset OccurredAt) : IDomainEvent;
