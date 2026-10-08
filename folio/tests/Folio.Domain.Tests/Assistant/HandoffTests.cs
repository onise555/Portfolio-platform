using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// "I'll pass this on to Onise": SPEC 3.3's last row, as two aggregates agreeing.
///
/// <para>The feedback is the durable half - a private note in the moderation queue, marked as
/// having come through the assistant, raising nothing of its own. The conversation is the half
/// that decided: it writes a line into the transcript and raises the event the owner hears. One
/// event for one handoff, which is why the note is silent.</para>
/// </summary>
public static class HandoffTests
{
    public static void Run()
    {
        Check.Section("Handoff / the note the assistant leaves");

        var clock = new FixedClock();
        var portfolioId = PortfolioId.New();
        var author = Author.Create("Nino", EmailAddress.Create("nino@studio.example").Value, null, "Asked through the assistant").Value;
        var body = FeedbackBody.Create("Could you call me about a Unity contract?").Value;

        var note = Feedback.HandOff(portfolioId, FeedbackPolicy.Default, author, body, clock);

        Check.Ok(note, "a handoff creates a feedback record");
        Check.True(note.Value.Kind == FeedbackKind.PrivateNote, "as a private note - nothing here is for the page");
        Check.True(note.Value.Status == ModerationStatus.Pending, "waiting in the queue like anything a visitor wrote");
        Check.True(note.Value.Source == FeedbackSource.Assistant, "and marked as having come through the assistant");
        Check.True(note.Value.DomainEvents.Count == 0,
            "raising nothing itself - the conversation raises the one event, so the owner is told once");

        var conversationId = ConversationId.New();
        var traced = Feedback.HandOff(portfolioId, FeedbackPolicy.Default, author, body, clock, conversationId).Value;
        Check.True(traced.ConversationId == conversationId && note.Value.ConversationId is null,
            "and it keeps the conversation it came from, so the whole transcript is one click away");

        // Screening decides publish or reject, and a private note is neither.
        Check.Fails(traced.Screen(ScreeningVerdict.Publish, "Looks fine.", clock), "feedback.private_note",
            "a model does not screen a private note");
        Check.True(traced.Status == ModerationStatus.Pending && traced.Screening is null, "which stays as it was");

        Check.Fails(Feedback.HandOff(portfolioId, new FeedbackPolicy(false, true, true, false), author, body, clock),
            "feedback.closed", "a portfolio that accepts no feedback accepts no handoff either");

        Check.Ok(Feedback.HandOff(portfolioId, new FeedbackPolicy(true, true, false, true), author, body, clock),
            "while a policy that demands a rating does not apply - there is nothing here to rate");

        Check.Section("Handoff / the conversation that decided");

        var conversation = Conversation.Create(portfolioId, ConversationFace.Visitor, "session-1", clock).Value;
        conversation.AddTurn(TurnRole.Visitor, "Can I talk to a person?", clock);

        var handed = conversation.HandOff(note.Value.Id, clock);

        Check.Ok(handed, "a visitor's conversation hands off");

        var raised = conversation.DomainEvents.OfType<ConversationHandedOff>().SingleOrDefault();

        Check.True(raised is not null && raised.FeedbackId == note.Value.Id && raised.PortfolioId == portfolioId,
            "raising the event that names the note, so the owner hears about this one");

        Check.True(conversation.Turns.Last().Role == TurnRole.System
                   && conversation.Turns.Last().Text.Contains("owner", StringComparison.OrdinalIgnoreCase),
            "and the transcript says so, so the visitor sees that it happened");

        var owner = Conversation.Create(portfolioId, ConversationFace.Owner, "session-2", clock, UserId.New()).Value;

        Check.Fails(owner.HandOff(note.Value.Id, clock), "conversation.visitor_only",
            "the owner's copilot has nobody to hand off to");

        var expired = Conversation.Create(portfolioId, ConversationFace.Visitor, "session-3", clock).Value;
        clock.Advance(Conversation.VisitorLifetime + TimeSpan.FromMinutes(1));

        Check.Fails(expired.HandOff(note.Value.Id, clock), "conversation.expired",
            "and a conversation that has ended cannot");
    }
}
