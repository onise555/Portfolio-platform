using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// The eighth aggregate, and the two rules that give it a shape.
///
/// <para>The first is privacy: SPEC 16.2 says a visitor is remembered only within the session
/// and that cross-visit recognition is not done. The second is the confirm step: SPEC 16.1 says
/// answering is autonomous but anything outward-facing stops for a person. Both are asserted as
/// refusals, because both are the kind of rule a system quietly stops honouring.</para>
/// </summary>
public static class ConversationTests
{
    public static void Run()
    {
        Check.Section("Conversation / privacy is the invariant");

        var clock = new FixedClock();
        var portfolio = PortfolioId.New();
        var owner = UserId.New();

        Check.Fails(Conversation.Create(portfolio, ConversationFace.Visitor, "  ", clock),
            "conversation.session", "a conversation needs a session key");
        Check.Fails(
            Conversation.Create(portfolio, ConversationFace.Visitor,
                new string('k', Conversation.MaxSessionKeyLength + 1), clock),
            "conversation.session", "and an over-long one is refused");

        // The rule that defines the type. A visitor transcript attached to a user is a record of
        // what a named person read, which the specification rules out.
        Check.Fails(
            Conversation.Create(portfolio, ConversationFace.Visitor, "session-1", clock, owner),
            "conversation.visitor_anonymous", "a visitor conversation cannot carry a user");

        Check.Fails(
            Conversation.Create(portfolio, ConversationFace.Owner, "session-2", clock),
            "conversation.owner_required", "and an owner conversation must name one");

        var visitor = Conversation.Create(portfolio, ConversationFace.Visitor, "session-1", clock).Value;
        Check.True(visitor.OwnerId is null, "a visitor session is anonymous");
        Check.True(visitor.ExpiresAt == clock.UtcNow.Add(Conversation.VisitorLifetime),
            "and expires on its own, which is what makes 'only within the session' true");

        var copilot = Conversation.Create(portfolio, ConversationFace.Owner, "session-2", clock, owner).Value;
        Check.True(copilot.ExpiresAt == clock.UtcNow.Add(Conversation.OwnerLifetime),
            "the owner's copilot keeps context for a working day");

        Check.Section("Conversation / the transcript");

        Check.Ok(visitor.AddTurn(TurnRole.Visitor, "What did you build in Unity?", clock),
            "a visitor turn is recorded");
        Check.Ok(visitor.AddTurn(TurnRole.Assistant, "Three games; the largest was...", clock),
            "and the answer to it");
        Check.True(visitor.Turns.Count == 2 && visitor.Turns[1].Order == 1,
            "order comes from position, so a transcript reads in sequence");

        Check.Fails(visitor.AddTurn(TurnRole.Visitor, "   ", clock), "turn.empty", "an empty turn is refused");
        Check.Fails(
            visitor.AddTurn(TurnRole.Visitor, new string('x', ConversationTurn.MaxTextLength + 1), clock),
            "turn.too_long", "and an over-long one");

        // A role that does not belong to the face would misattribute who said what.
        Check.Fails(visitor.AddTurn(TurnRole.Owner, "publish it", clock),
            "conversation.role_mismatch", "an owner cannot speak inside a visitor session");
        Check.Fails(copilot.AddTurn(TurnRole.Visitor, "hello", clock),
            "conversation.role_mismatch", "and a visitor cannot speak inside the copilot");

        Check.Section("Conversation / the confirm step");

        // The whole policy in one assertion: a visitor's assistant is read-only, because there
        // is no confirmation a visitor could give that would make publishing acceptable.
        Check.Fails(visitor.Propose("PublishWorkItem", "{}", clock),
            "conversation.visitor_readonly", "a visitor conversation cannot propose an owner's action");

        // SPEC 3.3's visitor tools are the exception the aggregate itself names: done for the
        // visitor, touching nothing of the owner's that was not already public.
        Check.Ok(visitor.Propose("send_cv", "{\"email\":\"jane@example.com\"}", clock),
            "a visitor may ask for the CV to be sent to their own address");
        Check.True(visitor.Pending is { Tool: "send_cv" }, "and it waits for the visitor's own confirmation");
        Check.Ok(visitor.Reject(clock), "which they can withdraw");
        Check.Fails(visitor.Propose("publish_work", "{\"slug\":\"x\"}", clock),
            "conversation.visitor_readonly", "but never an owner's tool, however it is spelled");
        Check.True(AssistantToolNames.IsVisitorTool(" Leave_Message ") && !AssistantToolNames.IsVisitorTool("create_share_link"),
            "the list of visitor tools is the aggregate's, case-insensitively");

        Check.Fails(copilot.Propose("  ", "{}", clock), "action.tool", "an action names a tool");
        Check.Ok(copilot.Propose("CreateShareLink", "{\"label\":\"TBC\"}", clock),
            "the copilot proposes an outward-facing action");
        Check.True(copilot.Pending is not null, "and it waits rather than happening");

        Check.Fails(copilot.Propose("PublishWorkItem", "{}", clock),
            "conversation.action_pending",
            "a second proposal is refused - one unconfirmed intention at a time is reasonable about");

        var confirmed = copilot.Confirm(clock);
        Check.True(confirmed.IsSuccess && confirmed.Value.Tool == "CreateShareLink",
            "confirming hands the action back for the ordinary handler to run");
        Check.True(copilot.Pending is null, "and clears it, so it cannot run twice");
        Check.Fails(copilot.Confirm(clock), "conversation.no_action", "confirming nothing is refused");

        Check.Ok(copilot.Propose("SendEmail", "{}", clock), "another action can be proposed after");
        Check.Ok(copilot.Reject(clock), "and rejected");
        Check.True(copilot.Pending is null, "which also clears it");
        Check.Fails(copilot.Reject(clock), "conversation.no_action", "rejecting nothing is refused");

        Check.Section("Conversation / expiry ends it");

        clock.Advance(Conversation.VisitorLifetime + TimeSpan.FromMinutes(1));

        Check.True(visitor.IsExpired(clock), "the visitor session has expired");
        Check.Fails(visitor.AddTurn(TurnRole.Visitor, "still there?", clock),
            "conversation.expired", "and stops accepting turns");
        // The copilot outlives the visitor by design, so it is still working at this point -
        // which is worth asserting, or the next line would prove nothing about lifetimes.
        Check.True(!copilot.IsExpired(clock),
            "the copilot is still alive, because its lifetime is a day and not four hours");

        clock.Advance(Conversation.OwnerLifetime);
        Check.Fails(copilot.Propose("PublishWorkItem", "{}", clock),
            "conversation.expired", "and once its own day is up, it cannot propose either");

        // Ending drops the transcript rather than keeping it: there is nothing the system is
        // entitled to remember about a visitor after their session.
        var ending = Conversation.Create(portfolio, ConversationFace.Visitor, "session-3", clock).Value;
        ending.AddTurn(TurnRole.Visitor, "one question", clock);
        Check.True(ending.Turns.Count == 1, "the session has a transcript");

        Check.Ok(ending.End(clock), "the session ends");
        Check.True(ending.Turns.Count == 0, "and the transcript is gone, not archived");
        Check.True(ending.IsExpired(clock), "an ended session is an expired one");
    }
}
