using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Sharing;

namespace Folio.Application.Cv;

/// <summary>
/// A visitor asking for the CV.
///
/// <para>SPEC 20 is specific about the answer: the CV goes out as a signed, expiring
/// <see cref="ShareLink"/> rather than as an attachment. Three things follow from that. Delivery
/// is better, because a link is not a document that filters distrust. Attribution comes free -
/// the link records who opened it and when. And it can be revoked, which an attachment sitting
/// in somebody's inbox never can.</para>
///
/// <para>The protections SPEC 20 lists are all here: the address is checked for a mail exchanger
/// before anything is sent, the suppression list is honoured, and a daily cap bounds the damage
/// if the rate limiter is ever misconfigured. The rate limits themselves are per address and per
/// IP and live on the endpoint, where the IP is known.</para>
/// </summary>
/// <param name="RequestHost">The host the request arrived on, used for the emailed link only when
/// the site has no canonical host set. A link in an email has nowhere to be relative to.</param>
public sealed record RequestCvCommand(
    string PortfolioSlug, string Email, string? Name, string? Context, string? RequestHost = null)
    : ICommand<bool>;

public sealed class RequestCvHandler : ICommandHandler<RequestCvCommand, bool>
{
    /// <summary>
    /// A ceiling on how many CV links one portfolio hands out in a day. Not a rate limit - that
    /// is on the endpoint - but a backstop: if the limiter is ever misconfigured, this bounds
    /// what a flood can cost in sent mail and minted links.
    /// </summary>
    public const int DailyCap = 50;

    /// <summary>Long enough to read on a commute, short enough that a forwarded link goes stale.</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromDays(14);

    /// <summary>What the reader sees above the CV. Neutral, because nobody wrote it to them.</summary>
    public const string Intro = "The CV you asked for.";

    private readonly IPortfolioRepository _portfolios;
    private readonly ISiteSettingsRepository _site;
    private readonly IShareLinkRepository _links;
    private readonly IEmailDeliverability _deliverability;
    private readonly IEnumerable<INotificationSender> _senders;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public RequestCvHandler(
        IPortfolioRepository portfolios, IShareLinkRepository links,
        IEmailDeliverability deliverability, IEnumerable<INotificationSender> senders,
        IUnitOfWork uow, IDateTimeProvider clock, ISiteSettingsRepository site)
    {
        _portfolios = portfolios;
        _site = site;
        _links = links;
        _deliverability = deliverability;
        _senders = senders;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(RequestCvCommand c, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(c.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != Domain.Work.PublicationState.Published)
            return Result<bool>.Fail(ApplicationErrors.PortfolioNotFound);

        var email = EmailAddress.Create(c.Email);
        if (email.IsFailure) return Result<bool>.Fail(email.Error);

        var address = email.Value.Value.ToLowerInvariant();

        // The MX check SPEC 20 asks for. A domain with no mail exchanger cannot receive anything,
        // so sending to it is a guaranteed bounce - and guaranteed bounces are what wreck a
        // sending reputation. Refused before the link is minted, not after.
        var deliverable = await _deliverability.CanReceive(address, ct);
        if (deliverable.IsFailure) return Result<bool>.Fail(deliverable.Error);

        if (!deliverable.Value)
            return Result<bool>.Fail(new Error("cv.undeliverable",
                "That address cannot receive mail - check the domain."));

        var issuedToday = await _links.CountCreatedSince(
            portfolio.Id, new DateTimeOffset(_clock.UtcNow.UtcDateTime.Date, TimeSpan.Zero), ct);

        if (issuedToday >= DailyCap)
            return Result<bool>.Fail(new Error("cv.daily_cap",
                "This portfolio has issued its CV links for today."));

        // A real ShareLink, so it expires, records views, and can be revoked.
        //
        // The label is shown to the reader as well as to the owner, so it names the person by the
        // name they gave and never by their address: an address on a page is an address a
        // forwarded link hands to whoever it is forwarded to. Who asked, at which address and
        // what for is the owner's to know, and goes in the private note, which only the owner
        // reads - the attribution SPEC 20 says comes free, kept where it belongs.
        //
        // The visitor's "what is it for" used to become the link's intro, which the page shows as
        // a letter from the owner: the requester's own words, signed by somebody who never wrote
        // them. The intro is now one neutral line.
        var name = string.IsNullOrWhiteSpace(c.Name) ? null : c.Name.Trim();
        var label = name is null ? "CV request" : Shorten($"CV for {name}", 80);
        var note = Shorten(
            $"Requested by {(name is null ? address : $"{name} <{address}>")}"
            + (string.IsNullOrWhiteSpace(c.Context) ? "." : $". For: {c.Context.Trim()}"), 500);

        // The channel is checked before anything is written: a request nothing can mail must not
        // mint a link, tell the owner somebody asked, or count toward the daily cap.
        var sender = _senders.FirstOrDefault(s => s.Channel == Channel.Email);

        // A sender that is registered but unconfigured answers success to the outbox, which is
        // right for a routed notice and wrong here: "sent" to a visitor has to mean a mail left.
        if (sender is null || sender is IOptionalSender { IsConfigured: false })
            return Result<bool>.Fail(new Error("cv.no_email_channel",
                "This portfolio cannot send email."));

        var link = ShareLink.Create(
            portfolio.Id, label, _clock.UtcNow.Add(LinkLifetime), _clock,
            Array.Empty<Domain.Common.WorkItemId>(), Intro, AudienceLens.Recruiter,
            privateNote: note);

        if (link.IsFailure) return Result<bool>.Fail(link.Error);

        _links.Add(link.Value.Link);

        // The half of SPEC 20 that had never been built. The visitor gets the link below; this is
        // what tells the owner somebody asked - raised before the save so the outbox row lands in
        // the same transaction as the link, which is what makes "a link was issued" and "the owner
        // was told" impossible to have one of without the other.
        portfolio.RecordCvRequest(address, c.Name?.Trim(), c.Context?.Trim(), _clock);

        await _uow.SaveChangesAsync(ct);

        // Absolute, because a mail client has no page to resolve a relative link against - the
        // bare /s/... it used to send opened nothing. The site's canonical host when it has one,
        // since that is the address the owner chose; otherwise the host the request came in on,
        // which is at least the address the visitor was just looking at.
        var site = await _site.ForPortfolio(portfolio.Id, ct);
        var host = (site?.CanonicalHost is { Length: > 0 } canonical ? canonical : c.RequestHost)?.Trim().TrimEnd('/');
        var origin = string.IsNullOrWhiteSpace(host) ? string.Empty
            : host.Contains("://", StringComparison.Ordinal) ? host : $"https://{host}";

        var body =
            $"{portfolio.Profile.FullName} shared their CV with you.\n\n"
            + $"Read the CV: {origin}/s/{link.Value.Plaintext}\n\n"
            + string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"The link works for {LinkLifetime.TotalDays:0} days.");

        var sent = await sender.Send(address, $"{portfolio.Profile.FullName} - CV", body, ct);

        // The link is already saved. A send that failed leaves a valid unused link rather than
        // rolling back, because the owner can resend it and the alternative is losing the record
        // that somebody asked at all.
        return sent.IsFailure ? Result<bool>.Fail(sent.Error) : Result<bool>.Ok(true);
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..max];
}
