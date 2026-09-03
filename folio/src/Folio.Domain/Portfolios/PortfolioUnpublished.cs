using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

/// <summary>
/// A portfolio was taken back off the public web.
///
/// <para>The counterpart to <see cref="PortfolioPublished"/>, and the more urgent of the two.
/// Publishing is allowed to appear gradually: a cached page that has not caught up yet shows
/// slightly less than exists, which nobody is harmed by. Withdrawal is the opposite - a cached
/// page that has not caught up still serves content its owner has just decided should not be
/// served, and does so for as long as the cache lives.</para>
/// </summary>
public sealed record PortfolioUnpublished(PortfolioId PortfolioId, string Slug, DateTimeOffset OccurredAt) : IDomainEvent;
