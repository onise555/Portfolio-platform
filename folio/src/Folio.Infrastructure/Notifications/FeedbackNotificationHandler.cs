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
        ILogger<FeedbackNotificationHandler> logger,
        PublicOrigin? origin = null)
        : base(db, senders, logger, origin) { }

    public override string EventType => nameof(FeedbackSubmitted);

    public override NotificationKind Produces => NotificationKind.NewFeedback;

    protected override async Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<FeedbackSubmitted>(message.Payload);

        var feedback = await Db.Feedbacks.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == payload.FeedbackId, ct);

        // The feedback itself is never translated - it is what somebody wrote, and rewriting it
        // would be putting words in their mouth. Only what this system says around it changes.
        // What the owner wants to know before the text: who, how many stars, about which piece,
        // from where, and how to reach them. The feedback's own origin is kept to the visit
        // module's rule - a country, a host, a page - so this says "from DE, via linkedin.com"
        // and never an address.
        string? piece = null;
        if (feedback?.Target.WorkItemId is { } workItemId)
            piece = await Db.WorkItems.AsNoTracking()
                .Where(w => w.Id == workItemId)
                .Select(w => w.Title + " (/work/" + w.Slug.Value + ")")
                .FirstOrDefaultAsync(ct);

        // A note about the portfolio may name one of the owner's faces - the Contact form's
        // "What is it about?" - and says it by the face's title, the way the owner named it.
        else if (feedback?.Target.Face is { } face)
            piece = (await Db.Portfolios.AsNoTracking().FirstOrDefaultAsync(p => p.Id == payload.PortfolioId, ct))
                ?.Professions.FirstOrDefault(p => string.Equals(p.Slug.Value, face, StringComparison.Ordinal))?.Title ?? face;

        var body = feedback is null
            ? new Text(
                "A new piece of feedback is waiting for moderation.",
                "ახალი გამოხმაურება მოდერაციას ელოდება.")
            : new Text(English(feedback, piece), Georgian(feedback, piece));

        // The two lines a notification draws: who, what kind, and what they wrote. Where from and
        // how to reach them wait in the admin a click away.
        var brief = feedback is null
            ? null
            : new Text($"{Who(feedback, english: true)}. {feedback.Body.Value}", $"{Who(feedback, english: false)}. {feedback.Body.Value}");

        return new Notice(
            payload.PortfolioId,
            NotificationKind.NewFeedback,
            Urgency.Normal,
            new Text("New feedback", "ახალი გამოხმაურება"),
            body,
            Actions(feedback),
            Open: $"/admin/feedback/{payload.FeedbackId.Value}",
            Brief: brief);
    }

    /// <summary>"Dato A. (Founder) · testimonial · ★★★★★" - the stars last, after what they rate.</summary>
    private static string Who(Feedback f, bool english)
    {
        var who = f.Author.DisplayName + (f.Author.Context is { } c ? $" ({c})" : string.Empty);
        var stars = f.Rating is { } r ? " · " + new string('★', r.Value) + new string('☆', 5 - r.Value) : string.Empty;
        return $"{who} · {Kind(f.Kind, english)}{stars}";
    }

    internal static string English(Feedback f, string? piece)
    {
        var lines = new List<string> { Who(f, english: true) };
        if (piece is not null) lines.Add($"About: {piece}");
        if (Origin(f.Origin, english: true) is { } from) lines.Add(from);
        if (f.Author.Email is { } email) lines.Add($"Contact: {email.Value}");
        lines.Add(string.Empty);
        lines.Add(f.Body.Value);
        return string.Join('\n', lines);
    }

    internal static string Georgian(Feedback f, string? piece)
    {
        var lines = new List<string> { Who(f, english: false) };
        if (piece is not null) lines.Add($"რაზე: {piece}");
        if (Origin(f.Origin, english: false) is { } from) lines.Add(from);
        if (f.Author.Email is { } email) lines.Add($"კონტაქტი: {email.Value}");
        lines.Add(string.Empty);
        lines.Add(f.Body.Value);
        return string.Join('\n', lines);
    }

    private static string Kind(FeedbackKind kind, bool english) => kind switch
    {
        FeedbackKind.Testimonial => english ? "testimonial" : "რეკომენდაცია",
        FeedbackKind.Question => english ? "question" : "კითხვა",
        _ => english ? "private note" : "პირადი შენიშვნა",
    };

    /// <summary>"From DE, via linkedin.com, on /work/signal-loss" - every part only when known.</summary>
    internal static string? Origin(FeedbackOrigin origin, bool english)
    {
        if (origin.IsUnknown) return null;
        var parts = new List<string>();
        if (origin.Country is not null) parts.Add(english ? $"from {origin.Country}" : $"{origin.Country}-დან");
        if (origin.ReferrerHost is not null) parts.Add(english ? $"via {origin.ReferrerHost}" : $"{origin.ReferrerHost}-ით");
        if (origin.Page is not null) parts.Add(english ? $"on {origin.Page}" : $"{origin.Page}-ზე");
        var sentence = string.Join(", ", parts);
        return english ? char.ToUpperInvariant(sentence[0]) + sentence[1..] : sentence;
    }

    /// <summary>
    /// SPEC 5's [Approve] [Reject] [Reply], under the message, on the channel that can draw them.
    ///
    /// <para>Only what the feedback can take. A policy that publishes on arrival leaves nothing
    /// to approve, so that notice offers only the reply; a reply is offered where it can land
    /// (on the page, or in the inbox of an author who left an address); and feedback that is gone
    /// by the time the message is delivered offers nothing, because every button would answer
    /// "not found".
    /// The data names the feedback, not the action's outcome: what happens when it is pressed
    /// is decided by the same use case the admin runs, through the webhook.</para>
    /// </summary>
    private static List<NoticeAction>? Actions(Feedback? feedback)
    {
        if (feedback is null) return null;

        var id = feedback.Id.Value.ToString("N");
        var actions = new List<NoticeAction>();

        // A private note is handled, not published or rejected, so it gets neither button.
        if (feedback.Status == ModerationStatus.Pending && feedback.Kind != FeedbackKind.PrivateNote)
        {
            actions.Add(new NoticeAction(new Text("Approve", "დამტკიცება"), $"fb:approve:{id}"));
            actions.Add(new NoticeAction(new Text("Reject", "უარყოფა"), $"fb:reject:{id}"));
        }

        // Reply writes where the words can go: under feedback that is on the page, or privately
        // to the author of a note or a question who left an address. A testimonial waiting for
        // approval has neither yet, and a button whose every answer is a refusal is not offered.
        var onPage = feedback.Status == ModerationStatus.Published;
        var answerable = feedback.Kind != FeedbackKind.Testimonial && feedback.Author.Email is not null;
        if (onPage || answerable)
            actions.Add(new NoticeAction(new Text("Reply", "პასუხი"), $"fb:reply:{id}"));

        return actions.Count == 0 ? null : actions;
    }
}
