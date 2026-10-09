using Folio.Application.Abstractions;
using Folio.Domain.Notifications;
using Folio.Domain.Sharing;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Tells the owner when somebody opens a link they sent.
///
/// <para>ARCHITECTURE 19's T11 asks for exactly this — <em>who you sent it to, who opened it, how
/// many times</em> — and every piece of it existed except this one. The domain raised
/// <c>ShareLinkOpened</c>, <see cref="NotificationKind.ShareLinkOpened"/> was already a value in
/// the enum, the settings could route it and the Telegram sender could deliver it. Nothing
/// subscribed, so the event was written to the outbox and dispatched to no one.</para>
///
/// <para>This is the notification with the most direct use in the whole system. A link is sent to
/// one named person, so its being opened is the single most informative thing that can happen on
/// this site: not "somebody visited" but "the studio you applied to is reading it now".</para>
///
/// <para>Low urgency, deliberately. It is worth knowing and it is never worth waking somebody for,
/// which is precisely what the urgency floor and quiet hours exist to express — and honouring them
/// is the difference between a useful notification and one that gets muted.</para>
/// </summary>
public sealed class ShareLinkOpenedNotificationHandler : NotificationHandler
{
    public ShareLinkOpenedNotificationHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<ShareLinkOpenedNotificationHandler> logger,
        PublicOrigin? origin = null)
        : base(db, senders, logger, origin) { }

    public override string EventType => nameof(ShareLinkOpened);

    public override NotificationKind Produces => NotificationKind.ShareLinkOpened;

    protected override async Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<ShareLinkOpened>(message.Payload);

        var link = await Db.ShareLinks.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == payload.ShareLinkId, ct);

        // Opened and then deleted before the message was delivered. At-least-once means handlers
        // meet a world that has moved on, and there is nothing useful left to say about a link
        // whose label is gone.
        if (link is null) return null;

        // The label is the whole value of the message: the owner wrote it to remember who the link
        // was for, so "Studio X — Unity Gameplay Programmer" is the notification.
        // The label stays as the owner wrote it, in both languages. It is their own note about who
        // the link was for, so translating it would be translating their handwriting.
        // Where from, when the edge said: "From DE, via linkedin.com." A code rather than a
        // name on purpose - a name needs a table and a language, a code needs neither and the
        // owner reads it at a glance. Nothing finer than that is known or kept (SPEC §4.4).
        var origin = (payload.Country, payload.ReferrerHost) switch
        {
            ({ } c, { } r) => new Text($" From {c}, via {r}.", $" {c}-დან, {r}-ით."),
            ({ } c, null) => new Text($" From {c}.", $" {c}-დან."),
            (null, { } r) => new Text($" Via {r}.", $" {r}-ით."),
            _ => new Text(string.Empty, string.Empty),
        };

        var body = link.ViewCount <= 1
            ? new Text(
                $"\"{link.Label}\" was opened for the first time.{origin.En}",
                $"„{link.Label}“ პირველად გაიხსნა.{origin.Ka}")
            : new Text(
                $"\"{link.Label}\" was opened again — {link.ViewCount} times now.{origin.En}",
                $"„{link.Label}“ კვლავ გაიხსნა — სულ {link.ViewCount}-ჯერ.{origin.Ka}");

        return new Notice(
            payload.PortfolioId,
            NotificationKind.ShareLinkOpened,
            Urgency.Low,
            new Text("Somebody opened your link", "ვიღაცამ თქვენი ბმული გახსნა"),
            body,
            Open: $"/admin/share-links/{link.Id.Value}",
            OpenLabel: new Text("See who opened it", "ნახეთ ვინ გახსნა"));
    }
}
