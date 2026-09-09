using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

/// <summary>
/// A link this portfolio cites has stopped answering.
///
/// <para>Portfolios rot outwards. An itch.io page comes down, a repository is made private, a
/// company site is redirected into a holding page, a video is removed - and none of it touches
/// this system, so nothing here notices. The owner finds out when a studio does, which is the
/// one moment it costs something.</para>
///
/// <para>Raised by the portfolio rather than by the checker that found it, so the fact travels
/// the same way every other fact here does: through the aggregate, into the outbox, out to
/// whichever channels the owner routed <c>LinkRotted</c> to. A background service writing a
/// notification directly would be a second way for something to reach the owner, and quiet hours
/// and urgency floors would apply to one of them and not the other.</para>
/// </summary>
public sealed record LinkRotted(
    PortfolioId PortfolioId, string Url, int Status, string Where, DateTimeOffset OccurredAt)
    : IDomainEvent;
