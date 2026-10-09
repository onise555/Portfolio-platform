using Folio.Application.Abstractions;
using Folio.Domain.Notifications;
using Folio.Domain.Portfolios;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Tells the owner that something their portfolio points at has stopped answering.
///
/// <para>Normal urgency, not low. A dead link is not an event to be woken for, and it is also not
/// something to find out about in a weekly digest: the cost of a rotted link is paid every time
/// somebody opens the page between it dying and it being noticed, and this portfolio exists to be
/// sent to people.</para>
///
/// <para>The message names where the link is rather than only what it is, because "the itch.io
/// page for Lighthouse" is something the owner can act on and a bare URL is something they have
/// to go and find.</para>
/// </summary>
public sealed class LinkRottedNotificationHandler : NotificationHandler
{
    public LinkRottedNotificationHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<LinkRottedNotificationHandler> logger,
        PublicOrigin? origin = null)
        : base(db, senders, logger, origin) { }

    public override string EventType => nameof(LinkRotted);

    public override NotificationKind Produces => NotificationKind.LinkRotted;

    protected override Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<LinkRotted>(message.Payload);

        // Zero means nothing answered at all - the host is gone, not just the page - and the two
        // are worth telling apart, because one is somebody's server being down and the other is a
        // domain that has lapsed.
        var reason = payload.Status == 0
            ? new Text("nothing answered", "პასუხი არ მოვიდა")
            : new Text($"answered {payload.Status}", $"დააბრუნა {payload.Status}");

        return Task.FromResult<Notice?>(new Notice(
            payload.PortfolioId,
            NotificationKind.LinkRotted,
            Urgency.Normal,
            new Text("A link on your portfolio is broken", "თქვენს პორტფოლიოში ბმული გაფუჭდა"),
            new Text(
                $"{payload.Where}: {payload.Url} {reason.En}.",
                $"{payload.Where}: {payload.Url} — {reason.Ka}."),
            Open: "/admin/work",
            OpenLabel: new Text("Fix it in the admin", "ადმინში გასწორება")));
    }
}
