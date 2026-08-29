using Folio.Domain.Common;

namespace Folio.Domain.Feedbacks;

public sealed class Feedback : AggregateRoot<FeedbackId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Feedback() { }
#pragma warning restore CS8618

    private Feedback(
        FeedbackId id, PortfolioId portfolioId, FeedbackTarget target, FeedbackKind kind,
        Author author, Rating? rating, FeedbackBody body, DateTimeOffset submittedAt, FeedbackSource source) : base(id)
    {
        PortfolioId = portfolioId;
        Target = target;
        Kind = kind;
        Author = author;
        Rating = rating;
        Body = body;
        SubmittedAt = submittedAt;
        Source = source;
        Status = ModerationStatus.Pending;
    }

    public PortfolioId PortfolioId { get; private set; }
    public FeedbackTarget Target { get; private set; }
    public FeedbackKind Kind { get; private set; }
    public Author Author { get; private set; }
    public Rating? Rating { get; private set; }
    public FeedbackBody Body { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public FeedbackSource Source { get; private set; }
    public ModerationStatus Status { get; private set; }
    public string? RejectionReason { get; private set; }
    public OwnerReply? Reply { get; private set; }

    public static Result<Feedback> Submit(
        PortfolioId portfolioId, FeedbackPolicy policy, FeedbackTarget target, FeedbackKind kind,
        Author author, Rating? rating, FeedbackBody body, IDateTimeProvider clock)
    {
        if (!policy.AcceptsFeedback)
            return Result<Feedback>.Fail(new Error("feedback.closed", "This portfolio is not accepting feedback."));
        if (!policy.AllowsAnonymous && author.IsAnonymous)
            return Result<Feedback>.Fail(new Error("feedback.auth_required", "Anonymous feedback is not allowed."));
        if (policy.RequiresRating && rating is null)
            return Result<Feedback>.Fail(new Error("feedback.rating_required", "A rating is required."));

        var feedback = new Feedback(FeedbackId.New(), portfolioId, target, kind, author, rating, body,
            clock.UtcNow, FeedbackSource.Visitor);
        feedback.Raise(new FeedbackSubmitted(feedback.Id, portfolioId, clock.UtcNow));

        if (!policy.RequiresApproval && kind != FeedbackKind.PrivateNote)
        {
            feedback.Status = ModerationStatus.Published;
            feedback.Raise(new FeedbackPublished(feedback.Id, portfolioId, clock.UtcNow));
        }

        return Result<Feedback>.Ok(feedback);
    }

    public static Result<Feedback> Import(
        PortfolioId portfolioId, FeedbackTarget target, FeedbackKind kind,
        Author author, Rating? rating, FeedbackBody body, IDateTimeProvider clock,
        DateTimeOffset? originalDate = null)
    {
        var feedback = new Feedback(FeedbackId.New(), portfolioId, target, kind, author, rating, body,
            originalDate ?? clock.UtcNow, FeedbackSource.Imported);
        feedback.Status = ModerationStatus.Published;
        feedback.Raise(new FeedbackPublished(feedback.Id, portfolioId, clock.UtcNow));
        return Result<Feedback>.Ok(feedback);
    }

    public Result Approve(IDateTimeProvider clock)
    {
        if (Status != ModerationStatus.Pending)
            return Result.Fail(new Error("feedback.not_pending", "Only pending feedback can be approved."));
        Status = ModerationStatus.Published;
        Raise(new FeedbackPublished(Id, PortfolioId, clock.UtcNow));
        return Result.Ok();
    }

    public Result Reject(string reason)
    {
        if (Status != ModerationStatus.Pending)
            return Result.Fail(new Error("feedback.not_pending", "Only pending feedback can be rejected."));
        if (string.IsNullOrWhiteSpace(reason))
            return Result.Fail(new Error("feedback.reason_required", "A rejection reason is required."));
        Status = ModerationStatus.Rejected;
        RejectionReason = reason.Trim();
        return Result.Ok();
    }

    /// <summary>
    /// Takes a published testimonial back off the site. Distinct from deletion: the record and
    /// its reason survive, which matters when the person who left it asks why it disappeared.
    /// </summary>
    public Result Withdraw(string reason)
    {
        if (Status != ModerationStatus.Published)
            return Result.Fail(new Error("feedback.not_published",
                "Only published feedback can be withdrawn."));

        if (string.IsNullOrWhiteSpace(reason))
            return Result.Fail(new Error("feedback.reason_required", "A reason is required."));

        Status = ModerationStatus.Rejected;
        RejectionReason = reason.Trim();
        return Result.Ok();
    }

    public Result ReplyTo(string text, IDateTimeProvider clock)
    {
        if (Status != ModerationStatus.Published)
            return Result.Fail(new Error("feedback.not_published", "Only published feedback can be replied to."));
        if (string.IsNullOrWhiteSpace(text) || text.Trim().Length > 2000)
            return Result.Fail(new Error("feedback.reply_invalid", "Reply is required (max 2000 chars)."));
        Reply = new OwnerReply(text.Trim(), clock.UtcNow);
        return Result.Ok();
    }
}
