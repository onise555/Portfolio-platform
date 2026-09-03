using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

/// <summary>
/// Something a visitor can see about this portfolio was edited.
///
/// <para>One event for ten mutators rather than ten events, because every subscriber that exists
/// or is likely to exist treats them identically: the cached public answer is no longer the
/// answer. <see cref="Area"/> is carried so a later subscriber that does care can tell them
/// apart without the event having to be split first.</para>
///
/// <para>Written after finding that it was missing. The CV, the sitemap, llms.txt and the
/// structured data are all cached for ten minutes under one tag, and the CV is built from
/// exactly the fields these mutators write - so editing a job title left the public CV serving
/// the previous one until the entry expired. Publishing had an event, the theme had an event,
/// the profile had an event; the ten methods that change the most-edited content on the page
/// had none, and nothing failed, because nothing was watching.</para>
/// </summary>
public sealed record PortfolioContentChanged(
    PortfolioId PortfolioId, string Area, DateTimeOffset OccurredAt) : IDomainEvent;
