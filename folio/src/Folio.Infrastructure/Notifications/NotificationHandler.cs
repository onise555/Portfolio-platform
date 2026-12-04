using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// What every notification handler does, so each one only has to say what it is about.
///
/// <para>Extracted when the second handler was written rather than before it: the first one had
/// no shape to share and inventing one would have been a guess. Now there are two, and the sixty
/// lines they have in common - ask the settings which channels apply, resolve the site's local
/// time for quiet hours, find a sender per channel, throw so the outbox retries - are the same
/// sixty lines in both. Copying them would have been two places for quiet hours to be
/// slightly different.</para>
///
/// <para>The subclass supplies the kind, the urgency and the words. Everything about routing stays
/// in <see cref="NotificationSettings"/>, which is the only place that decides who hears what.</para>
/// </summary>
public abstract class NotificationHandler : IOutboxMessageHandler
{
    protected NotificationHandler(
        FolioDbContext db, IEnumerable<INotificationSender> senders, ILogger logger, PublicOrigin? origin = null)
    {
        Db = db;
        Senders = senders;
        Logger = logger;
        Origin = origin ?? new PublicOrigin();
    }

    private PublicOrigin Origin { get; }

    protected FolioDbContext Db { get; }
    private IEnumerable<INotificationSender> Senders { get; }
    private ILogger Logger { get; }

    public abstract string EventType { get; }

    /// <summary>
    /// The kind of notification this handler can produce.
    ///
    /// <para>Declared rather than inferred, because <see cref="NotificationKind"/> has seven values
    /// and only two of them could ever be raised. The owner can set channels, quiet hours and an
    /// urgency floor for all seven, so five of those switches were preferences over an event that
    /// nothing in the system emits - configured carefully, saved, and permanently inert.</para>
    ///
    /// <para>Stating it here rather than reading it out of <see cref="Read"/> makes the set a
    /// compile-time fact, which is what <c>ContainerRules</c> checks against the enum: adding an
    /// eighth kind with nothing to raise it is then a failing test rather than a sixth dead
    /// switch.</para>
    /// </summary>
    public abstract NotificationKind Produces { get; }

    /// <summary>What this handler is about, and what it has to say. Null means say nothing.</summary>
    protected abstract Task<Notice?> Read(OutboxMessage message, CancellationToken ct);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var notice = await Read(message, ct);
        if (notice is null) return;

        var settings = await Db.NotificationSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.PortfolioId == notice.PortfolioId, ct);

        if (settings is null) return;   // nothing configured is not a failure

        // Judged at the moment this pass runs for: when it happened the first time, and the time
        // it was scheduled for when it comes back after being held.
        var at = message.NextAttemptAt ?? message.OccurredAt;
        var zone = await Zone(notice.PortfolioId, ct);
        var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

        // Quiet hours hold a notice for the morning rather than dropping it.
        if (settings.HeldUntil(notice.Kind, notice.Urgency, local) is { } resume)
            throw new OutboxDeferredException(NextOccurrence(at, resume, zone),
                $"{notice.Kind} held for the end of quiet hours at {resume:HH\\:mm}");

        var channels = settings.Route(notice.Kind, notice.Urgency, local);

        if (channels.Count == 0) return;

        // Resolved once for the message rather than per channel: the same person is on the other
        // end of the email and the Telegram note. They read one language and have one address.
        var recipient = await Recipient(notice.PortfolioId, ct);
        var subject = notice.Subject.For(recipient.Locale);
        var body = notice.Body.For(recipient.Locale);

        var actions = (notice.Actions ?? Array.Empty<NoticeAction>())
            .Select(a => new NotificationAction(a.Label.For(recipient.Locale), a.Data))
            .ToList();

        // Where to act on it, as a line the reader's channel can use: a button in an email and in
        // Telegram, a plain address in an SMS, and where a click goes in web push - whose sender
        // takes the line off, because an address in its two lines of text would only crowd them.
        var open = await OpenLink(notice, recipient.Locale, ct);
        var linked = open is null ? body : $"{body}\n\n{open}";

        // A lock screen holds a line or two: an SMS and a push say the brief when the notice has
        // one - who and what - rather than the first details of the full text and nothing of the rest.
        var brief = notice.Brief?.For(recipient.Locale) ?? body;
        var briefed = open is null ? brief : $"{brief}\n\n{open}";

        // SPEC 9's degradation row for Telegram reads "switch to mail", and until this it read
        // "retry five times and park": a Telegram outage threw on the first channel, the outbox
        // backed off for half an hour, and the owner - whose email address was known the whole
        // time - heard nothing. The failure is still recorded; what changes is that the same
        // notice goes by email in the same pass, and only when that fails too does the outbox
        // get the message back.
        Error? telegramFailure = null;
        var emailDelivered = false;

        foreach (var channel in channels)
        {
            var sender = Senders.FirstOrDefault(s => s.Channel == channel);

            if (sender is null)
            {
                // A configured channel with no sender behind it. Logged rather than thrown:
                // failing the whole message would also stop the channels that do work.
                Logger.LogWarning("No sender is registered for {Channel}.", channel);
                continue;
            }

            // Every channel except Telegram was once handed an empty address. EmailSender refused
            // it, the refusal was thrown, the outbox retried it five times and parked it - so an
            // email notification never arrived, and the log read like a broken SMTP server rather
            // than a missing line. The recipient is looked up now; the phone and the browsers
            // live on the settings, and web push is one address per browser.
            var addresses = Addresses(channel, settings, recipient.Email);

            // A channel with no address cannot deliver, and no number of retries will give it
            // one: parking the message would fill the outbox with work that a deploy, not a
            // retry, is needed to fix. Routing already drops these; this is the second net.
            if (addresses.Count == 0)
            {
                Logger.LogWarning(
                    "{Channel} has no address for portfolio {PortfolioId}; {Subject} was not sent.",
                    channel, notice.PortfolioId.Value, subject);
                continue;
            }

            foreach (var address in addresses)
            {
                var sent = await Deliver(sender, address, subject, channel is Channel.WebPush or Channel.Sms ? briefed : linked, actions, ct);

                if (sent.IsSuccess)
                {
                    if (channel == Channel.Email) emailDelivered = true;
                    continue;
                }

                if (channel == Channel.Telegram)
                {
                    // Not thrown yet. The outbox is the last resort, not the first: the owner
                    // has an email address and this pass is still running.
                    telegramFailure = sent.Error;

                    Logger.LogWarning(
                        "Telegram delivery of {Subject} failed: {Code} - {Message}.",
                        subject, sent.Error.Code, sent.Error.Message);

                    continue;
                }

                // Thrown so the outbox retries with backoff and eventually parks. Swallowing it
                // here would mark the message delivered and nobody would learn it never arrived.
                throw new InvalidOperationException(
                    $"{channel} delivery failed: {sent.Error.Code} - {sent.Error.Message}");
            }
        }

        if (telegramFailure is null) return;

        // Email was one of the routed channels and it went: the owner has the notice, and
        // retrying would only send it to them again.
        if (emailDelivered)
        {
            Logger.LogInformation(
                "{Subject} did not reach Telegram ({Code}) but went by email in the same pass.",
                subject, telegramFailure.Code);
            return;
        }

        await FallBackToEmail(recipient.Email, subject, linked, telegramFailure, ct);
    }

    /// <summary>
    /// "Open it in the admin: https://.../admin/feedback/..." in the reader's language, or the
    /// notice's own outside address. Null when the notice names nowhere, or the site's address is
    /// not known yet - a relative path in a message opens nothing.
    /// </summary>
    private async Task<string?> OpenLink(Notice notice, string locale, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(notice.Open)) return null;

        var label = (notice.OpenLabel ?? new Text("Open it in the admin", "ადმინში გახსნა")).For(locale);

        if (notice.Open.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || notice.Open.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return $"{label}: {notice.Open}";

        var origin = await Origin.Resolve(Db, notice.PortfolioId, ct);
        return origin is null ? null : $"{label}: {origin}{notice.Open}";
    }

    /// <summary>
    /// Where a channel delivers for this owner. One address for Telegram, email and SMS; one per
    /// subscribed browser for web push, because a phone and a laptop are two subscriptions and
    /// a notice is for the person, not the device.
    /// </summary>
    private static IReadOnlyList<string> Addresses(Channel channel, NotificationSettings settings, string email) =>
        channel switch
        {
            Channel.Telegram => One(settings.TelegramChatId),
            Channel.Email => One(email),
            Channel.Sms => One(settings.PhoneNumber),
            Channel.WebPush => settings.PushSubscriptions.Select(s => s.Endpoint).ToList(),
            _ => Array.Empty<string>(),
        };

    private static IReadOnlyList<string> One(string? address) =>
        string.IsNullOrWhiteSpace(address) ? Array.Empty<string>() : new[] { address };

    /// <summary>
    /// The actions go to a sender that can show them; everybody else gets the words. The plain
    /// path is untouched, so a channel that cannot draw a button never learns there was one.
    /// </summary>
    private static Task<Result> Deliver(
        INotificationSender sender, string address, string subject, string body,
        IReadOnlyList<NotificationAction> actions, CancellationToken ct) =>
        sender is IActionableNotificationSender able && actions.Count > 0
            ? able.Send(address, subject, body, actions, ct)
            : sender.Send(address, subject, body, ct);

    /// <summary>
    /// The Telegram row of SPEC 9's degradation matrix: the same notice, by mail, now.
    ///
    /// <para>Thrown through when nothing can take it - no email sender, no address, SMTP not
    /// configured, or the mail refused as well - because then the outbox's retry is the only
    /// thing left that might still reach somebody. An unconfigured email sender answers success
    /// by design (ADR-25), which is right for a routed channel and would here mark a message
    /// delivered that nobody is going to read; <see cref="IOptionalSender"/> is how the two are
    /// told apart.</para>
    /// </summary>
    private async Task FallBackToEmail(
        string address, string subject, string body, Error telegramFailure, CancellationToken ct)
    {
        var email = Senders.FirstOrDefault(s => s.Channel == Channel.Email);

        if (email is null || address.Length == 0 || email is IOptionalSender { IsConfigured: false })
            throw new InvalidOperationException(
                $"Telegram delivery failed: {telegramFailure.Code} - {telegramFailure.Message}; "
                + "there is no configured email to fall back to.");

        var mailed = await email.Send(address, subject, body, ct);

        if (mailed.IsFailure)
            throw new InvalidOperationException(
                $"Telegram delivery failed: {telegramFailure.Code} - {telegramFailure.Message}; "
                + $"the email fallback failed too: {mailed.Error.Code} - {mailed.Error.Message}");

        Logger.LogWarning(
            "{Subject} went by email to {Address} because Telegram failed ({Code}).",
            subject, address, telegramFailure.Code);
    }

    /// <summary>
    /// The site's own time zone. Falls back to UTC when it is unset or unknown to this machine,
    /// rather than throwing: a notification arriving at a slightly wrong hour is better than one
    /// that never arrives.
    /// </summary>
    private async Task<TimeZoneInfo> Zone(PortfolioId portfolioId, CancellationToken ct)
    {
        var zone = await Db.SiteSettings.AsNoTracking()
            .Where(s => s.PortfolioId == portfolioId)
            .Select(s => s.TimeZone)
            .FirstOrDefaultAsync(ct);

        if (string.IsNullOrWhiteSpace(zone)) return TimeZoneInfo.Utc;

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(zone);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            Logger.LogWarning("Unknown time zone {Zone}; quiet hours were judged in UTC.", zone);
            return TimeZoneInfo.Utc;
        }
    }

    /// <summary>The next moment after <paramref name="after"/> that reads <paramref name="time"/> on the site's clock.</summary>
    private static DateTimeOffset NextOccurrence(DateTimeOffset after, TimeOnly time, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(after, zone).DateTime;
        var candidate = local.Date.Add(time.ToTimeSpan());
        if (candidate <= local) candidate = candidate.AddDays(1);
        // A clock that skips the hour (the spring change) has no such moment that night; the
        // first one after the gap is when the window has ended.
        while (zone.IsInvalidTime(candidate)) candidate = candidate.AddMinutes(30);
        var utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(candidate, DateTimeKind.Unspecified), zone);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }

    /// <summary>
    /// One line of a notification, in every language this platform will write.
    ///
    /// <para>Two languages and two messages, so a resource framework would be more machinery than
    /// subject. What matters is the shape: the text is chosen when the recipient is known, not
    /// when the message is composed, so adding a language is a compiler error at each call site
    /// rather than a string that silently stays English.</para>
    /// </summary>
    protected sealed record Text(string En, string Ka)
    {
        public string For(string locale) =>
            string.Equals(locale, "ka", StringComparison.Ordinal) ? Ka : En;
    }

    /// <summary>
    /// Who to write to, and in which language.
    ///
    /// <para><c>User.Locale</c> was settable from the day it was written and nothing ever read it:
    /// an owner could put the whole site into Georgian, set their own preference to Georgian, and
    /// still be emailed in English about their own work. Resolved the same way and in the same
    /// place as the time zone above, because it is the same kind of fact - something about the
    /// recipient that has to be known before anything is sent.</para>
    ///
    /// <para>Joined rather than loaded: the owner is a different aggregate and there is no foreign
    /// key to follow, which is ARCHITECTURE 05 working as intended.</para>
    /// </summary>
    private async Task<(string Email, string Locale)> Recipient(PortfolioId portfolioId, CancellationToken ct)
    {
        var owner = await Db.Portfolios.AsNoTracking()
            .Where(p => p.Id == portfolioId)
            .Join(Db.Users.AsNoTracking(), p => p.OwnerId, u => u.Id,
                (p, u) => new { u.Email, u.Locale, u.Status })
            .FirstOrDefaultAsync(ct);

        // An erased owner's address is a placeholder; email skips it rather than bouncing off it.
        if (owner?.Status == Domain.Users.UserStatus.Deleted)
            return (string.Empty, Translation.Default);

        var locale = Translation.IsSupported(owner?.Locale)
            ? Translation.Normalise(owner!.Locale)
            : Translation.Default;

        return (owner?.Email.Value ?? string.Empty, locale);
    }

    /// <summary>
    /// Something the reader can do about a notice, in both languages, with the data that comes
    /// back when they do. Resolved to one language alongside the subject and body.
    /// </summary>
    protected sealed record NoticeAction(Text Label, string Data);

    /// <summary>
    /// One thing worth telling somebody, who it concerns, and - when there is something to be
    /// done about it from where it is read - what.
    /// </summary>
    /// <param name="Open">Where to act on it: an admin path ("/admin/feedback/{id}"), made absolute
    /// with the site's address, or an outside address used as it is.</param>
    /// <param name="OpenLabel">What the link says; "Open it in the admin" when not given.</param>
    /// <param name="Brief">The notice for a lock screen - an SMS, a push's two lines: who and what,
    /// without the details an email has room for; the body when not given.</param>
    protected sealed record Notice(
        PortfolioId PortfolioId, NotificationKind Kind, Urgency Urgency, Text Subject, Text Body,
        IReadOnlyList<NoticeAction>? Actions = null, string? Open = null, Text? OpenLabel = null,
        Text? Brief = null);
}
