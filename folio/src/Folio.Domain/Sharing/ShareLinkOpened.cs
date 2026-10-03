using Folio.Domain.Common;

namespace Folio.Domain.Sharing;

/// <summary>
/// Raised on every opening. Country and referrer host travel with it so the notification can say
/// "from DE, via linkedin.com" without reading the view log back; both are already reduced to
/// what SPEC §4.4 allows a notification to carry.
/// </summary>
public sealed record ShareLinkOpened(
    ShareLinkId ShareLinkId, PortfolioId PortfolioId, DateTimeOffset OccurredAt,
    string? Country = null, string? ReferrerHost = null) : IDomainEvent;
