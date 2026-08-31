using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class FeedbackTests
{
    public static void Run()
    {
        Check.Section("Feedback");

        var clock = new FixedClock();
        var pid = PortfolioId.New();
        var target = FeedbackTarget.ForPortfolio();
        var author = Author.Create("Chris").Value;
        var anon = Author.Create(null).Value;
        var body = FeedbackBody.Create("Great storyboards, fast turnaround.").Value;

        Check.Fails(FeedbackBody.Create("short"), "feedback.body_length", "sub-10-char body rejected");
        Check.Fails(Rating.Create(6), "feedback.rating_range", "rating of 6 rejected");
        Check.True(anon.IsAnonymous, "author without email/user is anonymous");

        var closed = FeedbackPolicy.Default with { AcceptsFeedback = false };
        Check.Fails(Feedback.Submit(pid, closed, target, FeedbackKind.Testimonial, author, null, body, clock),
            "feedback.closed", "closed policy rejects submission");

        var noAnon = FeedbackPolicy.Default with { AllowsAnonymous = false };
        Check.Fails(Feedback.Submit(pid, noAnon, target, FeedbackKind.Testimonial, anon, null, body, clock),
            "feedback.auth_required", "anonymous submission rejected when disallowed");

        var needsRating = FeedbackPolicy.Default with { RequiresRating = true };
        Check.Fails(Feedback.Submit(pid, needsRating, target, FeedbackKind.Testimonial, author, null, body, clock),
            "feedback.rating_required", "missing rating rejected when required");

        var pending = Feedback.Submit(pid, FeedbackPolicy.Default, target, FeedbackKind.Testimonial,
            author, Rating.Create(5).Value, body, clock).Value;
        Check.True(pending.Status == ModerationStatus.Pending, "default policy leaves feedback pending");
        Check.True(pending.DomainEvents.Any(e => e is FeedbackSubmitted), "submission raised FeedbackSubmitted");

        Check.Fails(pending.ReplyTo("Thanks!", clock), "feedback.not_published", "reply to pending rejected");
        Check.Fails(pending.Reject("  "), "feedback.reason_required", "blank rejection reason rejected");
        // A testimonial is published under someone's name, so the moment they agreed to that is
        // recorded rather than assumed. Approving without it is refused.
        Check.Fails(pending.Approve(clock), "feedback.consent_required",
            "a testimonial cannot be published before its author consented");
        Check.Ok(pending.RecordConsent(clock), "consent recorded");
        Check.Fails(pending.RecordConsent(clock), "feedback.consent_recorded",
            "consent is recorded once, not re-dated on every approval");

        Check.Ok(pending.Approve(clock), "pending feedback approved");
        Check.True(pending.DomainEvents.Any(e => e is FeedbackPublished), "approval raised FeedbackPublished");
        Check.Fails(pending.Approve(clock), "feedback.not_pending", "double approval rejected");
        Check.Ok(pending.ReplyTo("Thank you, Chris!", clock), "reply to published succeeds");

        var open = FeedbackPolicy.Default with { RequiresApproval = false };
        var auto = Feedback.Submit(pid, open, target, FeedbackKind.Testimonial, author, null, body, clock).Value;
        Check.True(auto.Status == ModerationStatus.Published, "no-approval policy auto-publishes");

        var note = Feedback.Submit(pid, open, target, FeedbackKind.PrivateNote, author, null, body, clock).Value;
        Check.True(note.Status == ModerationStatus.Pending, "private note never auto-publishes");

        Check.Section("Feedback / imported testimonials");

        var importedAuthor = Author.Create("Chris Berkenkamp", context: "Client — CEO series").Value;
        var imported = Feedback.Import(pid, FeedbackTarget.ForWorkItem(WorkItemId.New()), FeedbackKind.Testimonial,
            importedAuthor, Rating.Create(5).Value, body, clock, clock.UtcNow.AddMonths(-2)).Value;
        Check.True(imported.Status == ModerationStatus.Published, "imported feedback lands published");
        Check.True(imported.Source == FeedbackSource.Imported, "imported feedback marked as imported");
        Check.True(imported.DomainEvents.Any(e => e is FeedbackPublished)
                   && !imported.DomainEvents.Any(e => e is FeedbackSubmitted),
            "import raises Published but not Submitted");
        Check.Fails(Author.Create("Chris", context: new string('c', 121)),
            "feedback.author_context", "over-long author context rejected");
    }
}
