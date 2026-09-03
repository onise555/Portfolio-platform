using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

/// <summary>
/// The profile behind every public surface changed.
///
/// <para>SPEC 6.1's fourth eviction row - <c>ProfileUpdated → evict: portfolio:*, cv, jsonld</c> -
/// had nothing to fire on: the aggregate changed the profile silently. So a renamed person kept
/// the old name on the cached CV, the cached JSON-LD and every cached page, until each expired on
/// its own. The name is the single most visible thing on the site, which makes it the worst thing
/// to serve stale.</para>
/// </summary>
public sealed record ProfileUpdated(PortfolioId PortfolioId, DateTimeOffset OccurredAt) : IDomainEvent;
