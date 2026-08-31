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

    /// <summary>
    /// When the author agreed to have this published under their name, or null if they never did.
    ///
    /// <para>A testimonial carries a real person's name next to words about someone else's work,
    /// which is the author's reputation being spent, not the owner's. Consent to that is a moment
    /// with a date, so it is recorded rather than assumed from the fact that they wrote something:
    /// a note sent privately and a quote put on a public page are not the same permission. Without
    /// the timestamp there is nothing to show the person who later asks when they agreed.</para>
    /// </summary>
    public DateTimeOffset? ConsentedAt { get; private set; }

    public static Result<Feedback> Submit(
        PortfolioId portfolioId, FeedbackPolicy policy, FeedbackTarget target, FeedbackKind kind,
        Author author, Rating? rating, FeedbackBody body, IDateTimeProvider clock,
        bool consentsToPublication = false)
    {
        if (!policy.AcceptsFeedback)
            return Result<Feedback>.Fail(new Error("feedback.closed", "This portfolio is not accepting feedback."));
        if (!policy.AllowsAnonymous && author.IsAnonymous)
            return Result<Feedback>.Fail(new Error("feedback.auth_required", "Anonymous feedback is not allowed."));
        if (policy.RequiresRating && rating is null)
            return Result<Feedback>.Fail(new Error("feedback.rating_required", "A rating is required."));

        var feedback = new Feedback(FeedbackId.New(), portfolioId, target, kind, author, rating, body,
            clock.UtcNow, FeedbackSource.Visitor);


        // Consent belongs to the author and is given on the form, not granted by the owner at
        // approval: an owner who could consent on someone else's behalf would empty the field of
        // the only meaning it has. RecordConsent exists for the case where it arrives afterwards,
        // by reply, which is the other way a real person actually says yes.
        if (consentsToPublication) feedback.ConsentedAt = clock.UtcNow;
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
        // An import is the owner stating that the consent exists elsewhere - the testimonial was
        // written somewhere public and is being carried over. Recording the moment of import is
        // the honest version of that: it does not claim the author consented here, it records
        // when the claim was made and by which route.
        feedback.ConsentedAt = clock.UtcNow;
        feedback.Status = ModerationStatus.Published;
        feedback.Raise(new FeedbackPublished(feedback.Id, portfolioId, clock.UtcNow));
        return Result<Feedback>.Ok(feedback);
    }

    /// <summary>
    /// Records the moment the author agreed to be quoted publicly.
    ///
    /// <para>Recorded once. A second call would move the timestamp to the moment of the call, and
    /// a consent date that can be rewritten later is not evidence of anything.</para>
    /// </summary>
    public Result RecordConsent(IDateTimeProvider clock)
    {
        if (ConsentedAt is not null)
            return Result.Fail(new Error("feedback.consent_recorded",
                "Consent has already been recorded and cannot be re-dated."));

        ConsentedAt = clock.UtcNow;
        return Result.Ok();
    }

    public Result Approve(IDateTimeProvider clock)
    {
        if (Status != ModerationStatus.Pending)
            return Result.Fail(new Error("feedback.not_pending", "Only pending feedback can be approved."));

        // Approving a testimonial is what puts someone's name on the public page. The owner cannot
        // give that permission on their behalf, so an unconsented testimonial stays pending rather
        // than being published on the strength of the owner's word alone. A question or a private
        // note publishes nobody's endorsement and is unaffected.
        if (Kind == FeedbackKind.Testimonial && ConsentedAt is null)
            return Result.Fail(new Error("feedback.consent_required",
                "A testimonial cannot be published before its author consents."));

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
