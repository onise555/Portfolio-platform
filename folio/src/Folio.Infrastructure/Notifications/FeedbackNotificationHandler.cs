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
            body);
    }
}
