using Folio.Application.Abstractions;
using Folio.Domain.Feedbacks;
using Folio.Domain.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Turns a new piece of feedback into whatever the owner asked to be told about it.
///
/// <para>The routing decision belongs to <see cref="NotificationSettings"/> and is not repeated
/// here: this handler says what happened, and <see cref="NotificationHandler"/> asks which channels
/// apply. That is what keeps quiet hours and the urgency floor from being a rule that two places
/// implement slightly differently — and there are two handlers now, which is why the shared half
/// moved into a base class instead of being copied into the second one.</para>
///
/// <para>The local time those quiet hours are judged in comes from the site's own <c>TimeZone</c>,
/// in the base: quiet hours are a statement about the owner's night, and asking with UTC would
/// silence the wrong nine hours for most of the world.</para>
/// </summary>
public sealed class FeedbackNotificationHandler : NotificationHandler
{
    public FeedbackNotificationHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<FeedbackNotificationHandler> logger)
        : base(db, senders, logger) { }

    public override string EventType => nameof(FeedbackSubmitted);

    public override NotificationKind Produces => NotificationKind.NewFeedback;

    protected override async Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<FeedbackSubmitted>(message.Payload);

        var feedback = await Db.Feedbacks.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == payload.FeedbackId, ct);

        // The feedback itself is never translated - it is what somebody wrote, and rewriting it
        // would be putting words in their mouth. Only what this system says around it changes.
        var body = feedback is null
            ? new Text(
                "A new piece of feedback is waiting for moderation.",
                "ახალი გამოხმაურება მოდერაციას ელოდება.")
            : new Text(
                $"{feedback.Author.DisplayName} wrote:\n\n{feedback.Body.Value}",
                $"{feedback.Author.DisplayName} წერს:\n\n{feedback.Body.Value}");

        return new Notice(
            payload.PortfolioId,
            NotificationKind.NewFeedback,
            Urgency.Normal,
            new Text("New feedback", "ახალი გამოხმაურება"),
            body,
            Actions(feedback));
    }

    /// <summary>
    /// SPEC 5's [Approve] [Reject] [Reply], under the message, on the channel that can draw them.
    ///
    /// <para>Only what the feedback can take. A policy that publishes on arrival leaves nothing
    /// to approve, so that notice offers only the reply; and feedback that is gone by the time
    /// the message is delivered offers nothing, because every button would answer "not found".
    /// The data names the feedback, not the action's outcome: what happens when it is pressed
    /// is decided by the same use case the admin runs, through the webhook.</para>
    /// </summary>
    private static IReadOnlyList<NoticeAction>? Actions(Feedback? feedback)
    {
        if (feedback is null) return null;

        var id = feedback.Id.Value.ToString("N");
        var actions = new List<NoticeAction>();

        if (feedback.Status == ModerationStatus.Pending)
        {
            actions.Add(new NoticeAction(new Text("Approve", "დამტკიცება"), $"fb:approve:{id}"));
            actions.Add(new NoticeAction(new Text("Reject", "უარყოფა"), $"fb:reject:{id}"));
        }

        actions.Add(new NoticeAction(new Text("Reply", "პასუხი"), $"fb:reply:{id}"));
        return actions;
    }
}
