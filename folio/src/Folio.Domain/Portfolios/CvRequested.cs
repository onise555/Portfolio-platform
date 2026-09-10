using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

/// <summary>
/// Somebody asked for the CV and gave an address to send it to.
///
/// <para>SPEC 20 ends its description of <c>send_cv</c> with the half that had never been built:
/// the visitor gets the link, and <em>the owner gets a notification</em>. Everything needed for
/// the second half was already here - <c>NotificationKind.CvRequested</c> was a value in the enum,
/// the settings could route it, and both senders could deliver it. Nothing raised it, so the
/// switch in the settings page was a preference over an event that did not exist.</para>
///
/// <para>The allowance that let it sit there said the CV is a public GET and notifying on every
/// fetch would report crawlers. That is true of the GET and not of this: a request is somebody
/// typing their address into a form, passing an MX check and a rate limit. It is the highest
/// intent this site can observe - not "somebody visited" but "somebody wants to be able to
/// reply to you".</para>
///
/// <para>The portfolio is not changed by it, in the same way and for the same reason as
/// <see cref="LinkRotted"/>: a request is a fact about the world rather than about the page. It
/// travels through the aggregate anyway, because the outbox, the routing, the quiet hours and the
/// urgency floor all hang off a raised event, and a second path to the owner would honour none of
/// them.</para>
///
/// <para><paramref name="Email"/> is here because the notification is worth nothing without it -
/// "somebody asked for your CV" with no way to find out who is a worse message than none. It is
/// the visitor's own address, given for this purpose. The outbox redacts it once the message is
/// handled, the way the password-reset token is redacted, so it does not sit in a table forever.
/// </para>
/// </summary>
public sealed record CvRequested(
    PortfolioId PortfolioId,
    string Email,
    string? Name,
    string? Context,
    DateTimeOffset OccurredAt) : IDomainEvent;
