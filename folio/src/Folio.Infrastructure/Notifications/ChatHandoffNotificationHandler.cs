using Folio.Application.Abstractions;
using Folio.Domain.Assistant;
using Folio.Domain.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Tells the owner that a visitor asked the assistant for a person.
///
/// <para>SPEC 3.3's last row is a handoff that creates a feedback record, and SPEC 5 names
/// <c>ChatHandoff</c> among the kinds the owner can route. Until the conversation raised it, the
/// kind sat in the enum with an allowance saying nothing decided that a conversation should
/// reach a person. Now the visitor decides, the conversation records it, and this is what the
/// owner hears.</para>
///
/// <para>Normal urgency: somebody is waiting, which is more than a link being opened and less than
/// a build being down. It honours quiet hours, because a visitor who asked at three in the
/// morning will get their answer in the morning either way, and the message says who and what so
/// the owner can answer from the phone without opening the queue.</para>
/// </summary>
public sealed class ChatHandoffNotificationHandler : NotificationHandler
{
    public ChatHandoffNotificationHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<ChatHandoffNotificationHandler> logger,
        PublicOrigin? origin = null)
        : base(db, senders, logger, origin) { }

    public override string EventType => nameof(ConversationHandedOff);

    public override NotificationKind Produces => NotificationKind.ChatHandoff;

    protected override async Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<ConversationHandedOff>(message.Payload);

        var feedback = await Db.Feedbacks.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == payload.FeedbackId, ct);

        // The visitor's own words, verbatim, in both languages: it is what they wrote, and the
        // only thing the owner needs in order to answer. The record may be gone by the time the
        // message is delivered - moderated and deleted in the same minute - and then the fact of
        // the handoff is still worth a line.
        var body = feedback is null
            ? new Text(
                "A visitor asked the assistant to reach you. The message is in the moderation queue.",
                "ვიზიტორმა ასისტენტს სთხოვა, თქვენთან დაეკავშირებინა. შეტყობინება მოდერაციის რიგშია.")
            : new Text(
                $"{feedback.Author.DisplayName} asked the assistant to reach you:\n\n{feedback.Body.Value}",
                $"{feedback.Author.DisplayName} ასისტენტის მეშვეობით გწერთ:\n\n{feedback.Body.Value}");

        return new Notice(
            payload.PortfolioId,
            NotificationKind.ChatHandoff,
            Urgency.Normal,
            new Text("Somebody wants to reach you", "ვიღაცას თქვენთან დაკავშირება სურს"),
            body,
            Open: $"/admin/feedback/{payload.FeedbackId.Value}",
            OpenLabel: new Text("Read it and answer", "წაკითხვა და პასუხი"),
            Brief: feedback is null ? null : new Text(
                $"{feedback.Author.DisplayName}: {feedback.Body.Value}", $"{feedback.Author.DisplayName}: {feedback.Body.Value}"));
    }
}
