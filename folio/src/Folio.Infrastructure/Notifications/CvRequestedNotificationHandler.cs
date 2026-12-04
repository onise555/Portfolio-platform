using Folio.Application.Abstractions;
using Folio.Domain.Notifications;
using Folio.Domain.Portfolios;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Tells the owner that somebody asked for the CV, and who.
///
/// <para>SPEC 20 describes <c>send_cv</c> as two things happening: the visitor receives a signed,
/// expiring link, and the owner receives a notification. Only the first was built. The second had
/// every part in place - the kind was in the enum, the settings could route it, both senders could
/// deliver it - and no event to hang on, so the switch on the settings page was a preference over
/// something that never happened.</para>
///
/// <para><b>Normal urgency, not low.</b> A share link being opened is worth knowing about later;
/// this is somebody who typed their address in and is waiting to hear back. It still honours quiet
/// hours, because nothing here is worth waking somebody for - the floor and the window are how the
/// owner says which of these is which, and a handler that decided for them would be the reason
/// those settings stop being trusted.</para>
///
/// <para>The address is the message. "Somebody asked for your CV" with no way to find out who is
/// worse than no notification: it tells the owner something happened and leaves them unable to
/// act on it. <see cref="IRedactAfterHandling"/> is why that is safe to put in an outbox row -
/// the payload is cleared once the message is delivered, so the address does not outlive its
/// purpose in a table nobody reads.</para>
/// </summary>
public sealed class CvRequestedNotificationHandler : NotificationHandler, IRedactAfterHandling
{
    public CvRequestedNotificationHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<CvRequestedNotificationHandler> logger,
        PublicOrigin? origin = null)
        : base(db, senders, logger, origin) { }

    public override string EventType => nameof(CvRequested);

    public override NotificationKind Produces => NotificationKind.CvRequested;

    protected override Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<CvRequested>(message.Payload);

        // Who asked, in as much detail as they gave. The name is optional on the request, so the
        // address is what is always there and always the useful part.
        var who = string.IsNullOrWhiteSpace(payload.Name)
            ? payload.Email
            : $"{payload.Name} ({payload.Email})";

        // Their own words about why, when they left any. Kept verbatim in both languages for the
        // same reason a link's label is: it is what the visitor wrote, not something to translate.
        var because = string.IsNullOrWhiteSpace(payload.Context)
            ? new Text(string.Empty, string.Empty)
            : new Text($"\n\nThey said: \"{payload.Context}\"", $"\n\nმათ დაწერეს: „{payload.Context}“");

        var notice = new Notice(
            payload.PortfolioId,
            NotificationKind.CvRequested,
            Urgency.Normal,
            new Text("Somebody asked for your CV", "ვიღაცამ თქვენი CV მოითხოვა"),
            // The Georgian names the person after a label, as the feedback notice does ("კონტაქტი:"),
            // so no case ending is hung on a name and an address ("Lena R. (lena@...)-მ") and the
            // subject's words are not said twice.
            new Text(
                $"{who} requested your CV and has been sent a link to it.{because.For("en")}",
                $"ვინ: {who}. ბმული უკვე გაეგზავნა.{because.For("ka")}"),
            Open: "/admin/share-links",
            OpenLabel: new Text("See the link it was sent", "გაგზავნილი ბმულის ნახვა"));

        return Task.FromResult<Notice?>(notice);
    }
}
