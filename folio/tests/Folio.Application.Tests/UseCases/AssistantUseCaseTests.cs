using Folio.Application.Abstractions;
using Folio.Application.Assistant;
using Folio.Application.Assistant.Tools;
using Folio.Application.Contracts;
using Folio.Application.Cv;
using Folio.Application.Feedbacks;
using Folio.Application.Sharing;
using Folio.Application.Work;
using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// SPEC §3.3 and §15.7: the assistant proposes, a person confirms, and what runs is the
/// ordinary use case. The responder is scripted so the use case is what is under test.
/// </summary>
public static class AssistantUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId, Guid projectId)
    {
        Check.Section("Assistant / tools behind the confirm step");

        var slug = w.Portfolios.Items[new PortfolioId(portfolioId)].Slug.Value;
        var responder = new ScriptedResponder();
        var tools = new RecordingToolExecutor();
        var start = new StartConversationHandler(w.Conversations, w.Portfolios, w.Users, w.Settings, w.Uow, w.Clock);
        var send = new SendMessageHandler(w.Conversations, responder, tools, w.Uow, w.Clock);
        var confirm = new ConfirmActionHandler(w.Conversations, tools, w.Uow, w.Clock);

        var visitor = await start.Handle(new StartConversationCommand(slug, "visitor-key", null), default);
        Check.Ok(visitor, "a visitor starts a conversation");

        responder.Script = m => new AssistantReply("I can send it.",
            new AssistantProposal(AssistantToolNames.SendCv, "{\"email\":\"jane@example.com\"}"), []);
        var asked = await send.Handle(new SendMessageCommand(visitor.Value.Id, "visitor-key", "Send me the CV at jane@example.com"), default);
        Check.True(asked.IsSuccess && asked.Value.Pending is { Tool: "send_cv" } && tools.Ran.Count == 0,
            "a tool that reaches out is proposed and waits; nothing has run");

        var confirmed = await confirm.Handle(new ConfirmActionCommand(visitor.Value.Id, "visitor-key"), default);
        Check.True(confirmed.IsSuccess && tools.Ran.Count == 1 && tools.Ran[0].Tool == "send_cv"
                   && confirmed.Value.Outcome is { Summary: "ran send_cv" },
            "confirming runs the tool once and answers with what it did");
        var transcript = w.Conversations.Items[new ConversationId(visitor.Value.Id)];
        Check.True(transcript.Turns.Last().Role == TurnRole.System && transcript.Turns.Last().Text == "ran send_cv",
            "and the transcript records the outcome as a system turn");

        responder.Script = m => new AssistantReply("Opening it.",
            new AssistantProposal(AssistantToolNames.ShowProject, "{\"slug\":\"x\"}"), ["/work/x"]);
        var opened = await send.Handle(new SendMessageCommand(visitor.Value.Id, "visitor-key", "open x"), default);
        Check.True(opened.IsSuccess && opened.Value.Pending is null && opened.Value.Outcome is { Tool: "show_project", Url: "/somewhere" }
                   && opened.Value.Citations is { Count: 1 } && tools.Ran.Count == 2,
            "a tool that reaches nobody runs at once, with its outcome and the answer's citations on the reply");

        responder.Script = m => new AssistantReply("I cannot do that.",
            new AssistantProposal(AssistantToolNames.PublishWork, "{\"slug\":\"x\"}"), []);
        Check.Fails(await send.Handle(new SendMessageCommand(visitor.Value.Id, "visitor-key", "publish x"), default),
            "conversation.visitor_readonly", "a responder cannot turn a visitor's session into the owner's hands");

        tools.Next = Result<ToolOutcome>.Fail(new Error("cv.rate_limited", "Too many requests."));
        responder.Script = m => new AssistantReply("I can send it.",
            new AssistantProposal(AssistantToolNames.SendCv, "{\"email\":\"jane@example.com\"}"), []);
        var again = await start.Handle(new StartConversationCommand(slug, "visitor-two", null), default);
        await send.Handle(new SendMessageCommand(again.Value.Id, "visitor-two", "Send me the CV at jane@example.com"), default);
        Check.Fails(await confirm.Handle(new ConfirmActionCommand(again.Value.Id, "visitor-two"), default),
            "cv.rate_limited", "a tool's refusal comes back with its own stable code");
        Check.True(w.Conversations.Items[new ConversationId(again.Value.Id)].Turns.Last().Text.StartsWith("Could not send_cv", StringComparison.Ordinal),
            "and the transcript says so rather than showing a yes with nothing after it");
        tools.Next = null;

        Check.Section("Assistant / the executor runs the ordinary use cases");

        var feedback = new CannedHandler<SubmitFeedbackCommand, Guid>(_ => Result<Guid>.Ok(Guid.NewGuid()));
        var links = new CannedHandler<CreateShareLinkCommand, ShareLinkCreatedDto>(c =>
            Result<ShareLinkCreatedDto>.Ok(new ShareLinkCreatedDto(Guid.NewGuid(), "tok", "/s/tok")));
        var cv = new CannedHandler<RequestCvCommand, bool>(_ => Result<bool>.Ok(true));
        var publish = new CannedHandler<PublishWorkItemCommand, bool>(_ => Result<bool>.Ok(true));
        var unpublish = new CannedHandler<UnpublishWorkItemCommand, bool>(_ => Result<bool>.Ok(true));
        var executor = new ToolExecutor(w.Portfolios, w.Work, new NoBooking(), cv, feedback, links, publish, unpublish, w.Clock);
        var conversation = w.Conversations.Items[new ConversationId(visitor.Value.Id)];

        var message = await executor.Execute(conversation,
            PendingAction.Create("leave_message", "{\"body\":\"I liked the ledger piece.\",\"email\":\"jane@example.com\"}", w.Clock.UtcNow).Value, default);
        Check.True(message.IsSuccess && feedback.Received.Count == 1 && feedback.Received[0].Body == "I liked the ledger piece."
                   && feedback.Received[0].Kind == "Question" && feedback.Received[0].PortfolioId == portfolioId,
            "leave_message is feedback, through the feedback use case");

        var sent = await executor.Execute(conversation,
            PendingAction.Create("send_cv", "{\"email\":\"jane@example.com\",\"context\":\"Senior .NET\"}", w.Clock.UtcNow).Value, default);
        Check.True(sent.IsSuccess && cv.Received.Count == 1 && cv.Received[0].Email == "jane@example.com" && cv.Received[0].PortfolioSlug == slug,
            "send_cv is the CV request, with its own checks and limits");
        Check.Fails(await executor.Execute(conversation, PendingAction.Create("send_cv", "{}", w.Clock.UtcNow).Value, default),
            "assistant.email_required", "and not without an address");

        var projectSlug = w.Work.Items[new WorkItemId(projectId)].Slug.Value;
        var link = await executor.Execute(conversation,
            PendingAction.Create("get_share_link", "{\"lens\":\"engineer\",\"pieces\":[\"" + projectSlug + "\"],\"days\":7}", w.Clock.UtcNow).Value, default);
        Check.True(link.IsSuccess && links.Received.Count == 1 && links.Received[0].ActorId == owner
                   && links.Received[0].Lens == "Engineer" && links.Received[0].HighlightedWorkItems.Contains(projectId)
                   && link.Value.Url == "/s/tok",
            "get_share_link creates the owner's share link, as the owner, with the pieces asked for first");

        var shown = await executor.Execute(conversation,
            PendingAction.Create("show_project", "{\"slug\":\"" + projectSlug + "\"}", w.Clock.UtcNow).Value, default);
        Check.True(shown.IsSuccess && shown.Value.Url == "/work/" + projectSlug, "show_project answers with the piece's address");
        Check.Fails(await executor.Execute(conversation, PendingAction.Create("show_project", "{\"slug\":\"nope\"}", w.Clock.UtcNow).Value, default),
            "assistant.piece_not_found", "and refuses a piece that is not published");

        var booked = await executor.Execute(conversation, PendingAction.Create("book_call", "{}", w.Clock.UtcNow).Value, default);
        Check.True(booked.IsSuccess && booked.Value.Url is not null,
            "book_call with no calendar falls back to the booking address on the contact card");

        Check.Fails(await executor.Execute(conversation, PendingAction.Create("publish_work", "{\"slug\":\"x\"}", w.Clock.UtcNow).Value, default),
            "assistant.tool_face", "an owner's tool does not run in a visitor's conversation, whatever was proposed");

        Check.Section("Assistant / the owner reads the transcripts");

        var list = new ListConversationsHandler(w.Conversations, w.Portfolios);
        var listed = await list.Handle(new ListConversationsQuery(owner, portfolioId), default);
        Check.True(listed.IsSuccess && listed.Value.Count >= 2 && listed.Value.All(c => c.Face == "Visitor")
                   && listed.Value.Any(c => c.FirstQuestion == "Send me the CV at jane@example.com"),
            "the owner sees every conversation with its first question, and no visitor identity");
        Check.Fails(await list.Handle(new ListConversationsQuery(Guid.NewGuid(), portfolioId), default),
            "portfolio.forbidden", "a stranger cannot read them");
        var read = new ReadConversationHandler(w.Conversations, w.Portfolios);
        var whole = await read.Handle(new ReadConversationQuery(owner, portfolioId, visitor.Value.Id), default);
        Check.True(whole.IsSuccess && whole.Value.Turns.Count >= 4, "and can read one whole");

        Check.Section("Assistant / the openers under the launcher");

        var suggest = new GetAssistantSuggestionsHandler(w.Portfolios, w.Work);
        var openers = await suggest.Handle(new GetAssistantSuggestionsQuery(slug), default);
        Check.True(openers.IsSuccess && openers.Value.Questions.Count is >= 1 and <= GetAssistantSuggestionsHandler.Max
                   && openers.Value.Questions.Any(q => q.Contains("open to work", StringComparison.OrdinalIgnoreCase)
                                                       || q.Contains("working on", StringComparison.OrdinalIgnoreCase)),
            "a published portfolio offers up to four openers, one of them about availability");
        Check.True(openers.IsSuccess && openers.Value.Questions.Distinct(StringComparer.Ordinal).Count() == openers.Value.Questions.Count,
            "and none of them twice");
        var georgian = await suggest.Handle(new GetAssistantSuggestionsQuery(slug, "ka"), default);
        Check.True(georgian.IsSuccess && georgian.Value.Questions.Count == openers.Value.Questions.Count
                   && georgian.Value.Questions.Any(q => q.Contains("მუშაობთ", StringComparison.Ordinal) || q.Contains("ღია ხართ", StringComparison.Ordinal)),
            "and asked in Georgian, the same openers come in Georgian");
        Check.Fails(await suggest.Handle(new GetAssistantSuggestionsQuery("no-such-portfolio"), default),
            "portfolio.not_found", "a portfolio that is not there offers none");
    }
}
