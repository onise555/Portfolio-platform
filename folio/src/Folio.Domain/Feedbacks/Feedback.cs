using Folio.Domain.Common;

namespace Folio.Domain.Feedbacks;

public sealed class Feedback : AggregateRoot<FeedbackId>
{
    /// <summary>Long enough for a consent paragraph, short enough not to be an essay store.</summary>
    public const int MaxConsentText = 1_000;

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

    /// <summary>Where it came from: country, referrer host, the page on this site. Never who.</summary>
    public FeedbackOrigin Origin { get; private set; } = FeedbackOrigin.Unknown;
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

    /// <summary>
    /// The exact wording the author agreed to, captured at the moment they agreed.
    ///
    /// <para>A timestamp alone records that consent happened; it does not record what was
    /// consented to. If the form's wording is later changed, every stored `ConsentedAt` silently
    /// starts meaning something its author never read. Keeping the text makes the record
    /// self-contained and is what makes it worth anything if it is ever questioned.</para>
    /// </summary>
    public string? ConsentText { get; private set; }

    /// <summary>When it became public. Distinct from <see cref="ConsentedAt"/>: an author may
    /// consent weeks before the owner gets round to moderating.</summary>
    public DateTimeOffset? PublishedAt { get; private set; }

    /// <summary>Who moderated it, and when. An audit trail of one decision that is somebody's
    /// reputation - approving a testimonial puts a name on a public page.</summary>
    public UserId? ModeratedBy { get; private set; }

    public DateTimeOffset? ModeratedAt { get; private set; }

    public const int MaxScreeningNote = 500;

    /// <summary>SPEC §3.5: what the automatic screening decided, when, and in a sentence why.
    /// Null until something screened it; a feedback no model ever saw says so by saying nothing.</summary>
    public ScreeningOutcome? Screening { get; private set; }

    public string? ScreeningNote { get; private set; }

    public DateTimeOffset? ScreenedAt { get; private set; }

    /// <summary>
    /// The assistant conversation this was handed off from, when it was. The note carries the
    /// transcript's gist in its body; this is the way back to the whole of it.
    /// </summary>
    public ConversationId? ConversationId { get; private set; }

    /// <summary>When the owner marked it dealt with. Null while it is open.</summary>
    public DateTimeOffset? HandledAt { get; private set; }

    public const int MaxAnswerLength = 5_000;

    /// <summary>
    /// What the owner last wrote back privately, by email, and when. Kept so the queue shows that
    /// the person was answered and with what - the mail itself leaves no trace here otherwise.
    /// </summary>
    public string? Answer { get; private set; }

    public DateTimeOffset? AnsweredAt { get; private set; }

    public static Result<Feedback> Submit(
        PortfolioId portfolioId, FeedbackPolicy policy, FeedbackTarget target, FeedbackKind kind,
        Author author, Rating? rating, FeedbackBody body, IDateTimeProvider clock,
        bool consentsToPublication = false, string? consentText = null, FeedbackOrigin? origin = null)
    {
        if (!policy.AcceptsFeedback)
            return Result<Feedback>.Fail(new Error("feedback.closed", "This portfolio is not accepting feedback."));
        if (!policy.AllowsAnonymous && author.IsAnonymous)
            return Result<Feedback>.Fail(new Error("feedback.auth_required", "Anonymous feedback is not allowed."));
        // A rating is a testimonial's: stars on a question or on a private note rate nothing, and
        // a policy that asks for them is asking about endorsements. Requiring one everywhere made
        // a visitor invent a score to send a recruiter's note.
        if (kind == FeedbackKind.Testimonial && policy.RequiresRating && rating is null)
            return Result<Feedback>.Fail(new Error("feedback.rating_required", "A rating is required."));

        var feedback = new Feedback(FeedbackId.New(), portfolioId, target, kind, author, rating, body,
            clock.UtcNow, FeedbackSource.Visitor)
        {
            Origin = origin ?? FeedbackOrigin.Unknown,
        };


        // Consent belongs to the author and is given on the form, not granted by the owner at
        // approval: an owner who could consent on someone else's behalf would empty the field of
        // the only meaning it has. RecordConsent exists for the case where it arrives afterwards,
        // by reply, which is the other way a real person actually says yes.
        if (consentsToPublication)
        {
            feedback.ConsentedAt = clock.UtcNow;

            // The wording travels with the consent on this path too. A record that says only
            // "they agreed" is worth much less than one that says what they agreed to.
            feedback.ConsentText = Trim(consentText);
        }
        feedback.Raise(new FeedbackSubmitted(feedback.Id, portfolioId, clock.UtcNow));

        if (!policy.RequiresApproval && kind != FeedbackKind.PrivateNote)
        {
            feedback.Status = ModerationStatus.Published;
            feedback.PublishedAt = clock.UtcNow;
            feedback.Raise(new FeedbackPublished(feedback.Id, portfolioId, clock.UtcNow));
        }

        return Result<Feedback>.Ok(feedback);
    }

    /// <summary>
    /// SPEC 3.3's last row: "I'll pass this on" creates a feedback record.
    ///
    /// <para>A private note, because nothing a visitor said to the assistant is for the page; in
    /// the queue, because that is where the owner reads what visitors wrote; and marked as having
    /// come through the assistant, so it is not mistaken for a form. The policy's one rule that
    /// applies is whether feedback is accepted at all - a rating is for a testimonial and there
    /// is nothing here to rate, and "anonymous" means a visitor who gave no address, which is
    /// precisely the visitor who most needs the assistant to carry the message.</para>
    ///
    /// <para>Raises nothing. The conversation that decided to hand off raises
    /// <c>ConversationHandedOff</c>, and that is the owner's one notice; a <c>FeedbackSubmitted</c>
    /// here as well would tell them twice about one message.</para>
    /// </summary>
    public static Result<Feedback> HandOff(
        PortfolioId portfolioId, FeedbackPolicy policy, Author author, FeedbackBody body, IDateTimeProvider clock,
        ConversationId? conversation = null)
    {
        if (!policy.AcceptsFeedback)
            return Result<Feedback>.Fail(new Error("feedback.closed", "This portfolio is not accepting feedback."));

        return Result<Feedback>.Ok(new Feedback(
            FeedbackId.New(), portfolioId, FeedbackTarget.ForPortfolio(), FeedbackKind.PrivateNote,
            author, null, body, clock.UtcNow, FeedbackSource.Assistant)
        {
            ConversationId = conversation,
        });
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

        // Said plainly in the record itself, because the alternative is a stored consent that
        // looks exactly like one the author gave on this site.
        feedback.ConsentText = "Imported by the owner: consent was given where this was published.";

        feedback.Status = ModerationStatus.Published;
        feedback.PublishedAt = clock.UtcNow;
        feedback.Raise(new FeedbackPublished(feedback.Id, portfolioId, clock.UtcNow));
        return Result<Feedback>.Ok(feedback);
    }

    /// <summary>
    /// Records the moment the author agreed to be quoted publicly.
    ///
    /// <para>Recorded once. A second call would move the timestamp to the moment of the call, and
    /// a consent date that can be rewritten later is not evidence of anything.</para>
    /// </summary>
    /// <summary>
    /// Re-aims feedback at the portfolio because the work item it was about is gone.
    ///
    /// <para>The feedback itself is kept. Somebody wrote it, and deleting their words because the
    /// owner deleted a page would be answering one person's decision by discarding another's.
    /// What cannot stay is the pointer: <c>TargetKind.WorkItem</c> with an id behind nothing
    /// renders as feedback about a page that will not load.</para>
    /// </summary>
    public bool Detach()
    {
        if (Target.Kind != TargetKind.WorkItem) return false;

        Target = FeedbackTarget.ForPortfolio();
        return true;
    }

    public Result RecordConsent(IDateTimeProvider clock, string? consentText = null)
    {
        if (ConsentedAt is not null)
            return Result.Fail(new Error("feedback.consent_recorded",
                "Consent has already been recorded and cannot be re-dated."));

        ConsentedAt = clock.UtcNow;
        ConsentText = Trim(consentText);
        return Result.Ok();
    }

    private static string? Trim(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null
        : text.Trim().Length > MaxConsentText ? text.Trim()[..MaxConsentText]
        : text.Trim();

    /// <summary>
    /// A private note is not a candidate for the page, so it is neither published nor rejected:
    /// approving one would publish words written to the owner alone, and rejecting one would tell
    /// the queue it was judged. It is handled (<see cref="MarkHandled"/>) instead.
    /// </summary>
    private static readonly Error PrivateNoteNotModerated = new("feedback.private_note",
        "A private note is handled, not published or rejected; mark it handled instead.");

    public Result Approve(IDateTimeProvider clock, UserId? moderatedBy = null)
    {
        if (Kind == FeedbackKind.PrivateNote) return Result.Fail(PrivateNoteNotModerated);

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
        PublishedAt = clock.UtcNow;
        ModeratedBy = moderatedBy;
        ModeratedAt = clock.UtcNow;

        Raise(new FeedbackPublished(Id, PortfolioId, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// SPEC §3.5's row: new feedback → Published | Rejected | Escalated, and when the model is
    /// down → Pending, which is the state this is never called in. Once per item: a second
    /// screening would overwrite the note the owner may already be reading.
    ///
    /// <para>A verdict to publish is still the ordinary approval, with the ordinary refusals: a
    /// testimonial whose author has not consented cannot be put under their name by a model any
    /// more than by the owner, so it is escalated instead, with the reason spelled out. A
    /// verdict to reject is the ordinary rejection with the screening's sentence as the reason,
    /// which is what the owner sees next to it and what the author is told if they ask.</para>
    /// </summary>
    public Result Screen(ScreeningVerdict verdict, string note, IDateTimeProvider clock)
    {
        // Screening decides publish or reject, and a private note is neither.
        if (Kind == FeedbackKind.PrivateNote) return Result.Fail(PrivateNoteNotModerated);

        if (Status != ModerationStatus.Pending)
            return Result.Fail(new Error("feedback.not_pending", "Only pending feedback can be screened."));
        if (Screening is not null)
            return Result.Fail(new Error("feedback.screened", "This feedback has already been screened."));
        if (string.IsNullOrWhiteSpace(note))
            return Result.Fail(new Error("feedback.screening_note", "A screening needs a sentence saying why."));

        var trimmed = note.Trim();
        if (trimmed.Length > MaxScreeningNote) trimmed = trimmed[..MaxScreeningNote];

        switch (verdict)
        {
            case ScreeningVerdict.Publish:
                var approved = Approve(clock);
                if (approved.IsSuccess)
                {
                    Screening = ScreeningOutcome.Published;
                    break;
                }

                Screening = ScreeningOutcome.Escalated;
                trimmed = Shorten($"{trimmed} Not published automatically: {approved.Error.Message}");
                break;

            case ScreeningVerdict.Reject:
                var rejected = Reject(trimmed);
                if (rejected.IsFailure) return rejected;
                Screening = ScreeningOutcome.Rejected;
                break;

            default:
                Screening = ScreeningOutcome.Escalated;
                break;
        }

        ScreeningNote = trimmed;
        ScreenedAt = clock.UtcNow;
        return Result.Ok();
    }

    private static string Shorten(string text) =>
        text.Length <= MaxScreeningNote ? text : text[..MaxScreeningNote];

    public Result Reject(string reason)
    {
        if (Kind == FeedbackKind.PrivateNote) return Result.Fail(PrivateNoteNotModerated);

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

    private static readonly Error NotPrivate = new("feedback.not_private",
        "Only a private note or a question is handled or answered privately; a testimonial is published or rejected.");

    /// <summary>
    /// Marks a private note or a question as dealt with. Out of the open queue, still in the
    /// record, and nothing about it becomes public - which is the whole difference from approving.
    /// </summary>
    public Result MarkHandled(IDateTimeProvider clock)
    {
        if (Kind == FeedbackKind.Testimonial) return Result.Fail(NotPrivate);

        if (Status != ModerationStatus.Pending)
            return Result.Fail(new Error("feedback.not_pending", "Only open feedback can be marked handled."));

        Status = ModerationStatus.Handled;
        HandledAt = clock.UtcNow;
        return Result.Ok();
    }

    /// <summary>Back to open, for a note marked handled too soon. Its answer, if any, stays.</summary>
    public Result Reopen()
    {
        if (Status != ModerationStatus.Handled)
            return Result.Fail(new Error("feedback.not_handled", "Only handled feedback can be reopened."));

        Status = ModerationStatus.Pending;
        HandledAt = null;
        return Result.Ok();
    }

    /// <summary>
    /// Answers the author privately, by email. The mail is sent from the outbox off the event this
    /// raises; what stays here is the text and when, so the queue says the person was answered.
    ///
    /// <para>A private note that was open is handled by being answered - answering is dealing with
    /// it. A question is left where it is, because a question may still go on the page with a
    /// public reply, and handling it would take that choice away.</para>
    ///
    /// <para>Answering again is allowed and replaces what is kept: a conversation by email has
    /// more than one turn, and the latest is the one the owner needs to see.</para>
    /// </summary>
    public Result AnswerPrivately(string? text, IDateTimeProvider clock)
    {
        if (Kind == FeedbackKind.Testimonial) return Result.Fail(NotPrivate);

        if (Author.Email is not { } to)
            return Result.Fail(new Error("feedback.no_author_email",
                "The author left no email address, so there is nowhere to send an answer."));

        if (string.IsNullOrWhiteSpace(text) || text.Trim().Length > MaxAnswerLength)
            return Result.Fail(new Error("feedback.answer_invalid",
                $"An answer is required (max {MaxAnswerLength} chars)."));

        Answer = text.Trim();
        AnsweredAt = clock.UtcNow;

        if (Kind == FeedbackKind.PrivateNote && Status == ModerationStatus.Pending)
        {
            Status = ModerationStatus.Handled;
            HandledAt = clock.UtcNow;
        }

        Raise(new FeedbackAnswered(Id, PortfolioId, to.Value, Author.DisplayName, Answer, clock.UtcNow));
        return Result.Ok();
    }
}
