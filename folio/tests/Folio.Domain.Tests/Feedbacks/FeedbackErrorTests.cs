using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>Feedback's remaining stable error codes, each provoked once (BUILD-PLAN C45).</summary>
public static class FeedbackErrorTests
{
    public static void Run()
    {
        Check.Section("Feedback / Error codes");

        Check.Fails(Author.Create(new string('n', 81)), "feedback.author_name", "81-character display name rejected");

        var clock = new FixedClock();
        var open = FeedbackPolicy.Default with { RequiresApproval = false };
        var published = Feedback.Submit(PortfolioId.New(), open, FeedbackTarget.ForPortfolio(), FeedbackKind.Testimonial,
            Author.Create("Chris").Value, null, FeedbackBody.Create("Great storyboards, fast turnaround.").Value, clock).Value;
        Check.Fails(published.ReplyTo("  ", clock), "feedback.reply_invalid", "a blank reply rejected");
        Check.Fails(published.ReplyTo(new string('r', 2001), clock), "feedback.reply_invalid", "a 2001-character reply rejected");
    }
}
