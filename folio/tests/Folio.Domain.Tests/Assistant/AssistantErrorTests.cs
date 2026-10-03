using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>The conversation's remaining stable error codes, each provoked once (BUILD-PLAN C45).</summary>
public static class AssistantErrorTests
{
    public static void Run()
    {
        Check.Section("Assistant / Error codes");

        var clock = new FixedClock();
        Check.Fails(ConversationTurn.Create(-1, TurnRole.Visitor, "Hello", clock.UtcNow), "turn.order", "negative turn order rejected");
        Check.Fails(PendingAction.Create("send_mail", new string('{', PendingAction.MaxArgumentsLength + 1), clock.UtcNow),
            "action.too_long", "over-long action arguments rejected");

        var conversation = Conversation.Create(PortfolioId.New(), ConversationFace.Visitor, "session-1", clock).Value;
        for (var i = 0; i < Conversation.MaxTurns; i++)
            conversation.AddTurn(i % 2 == 0 ? TurnRole.Visitor : TurnRole.Assistant, $"Turn {i}", clock);
        Check.True(conversation.Turns.Count == Conversation.MaxTurns, "two hundred turns recorded");
        Check.Fails(conversation.AddTurn(TurnRole.Visitor, "One more", clock), "conversation.too_long", "a 201st turn rejected");
    }
}
