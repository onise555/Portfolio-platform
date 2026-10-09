using System.Text.Json;
using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Assistant;
using Folio.Application.Contracts;

namespace Folio.Api.Endpoints;

/// <summary>
/// The assistant's two faces over one set of routes.
///
/// <para>Anonymous, because a visitor has no account and the specification says their memory
/// lives only inside the session. The session key is the authorization: it is minted with the
/// conversation, held by the caller, and checked on every later call - so knowing a conversation
/// id is not enough to read somebody else's transcript.</para>
///
/// <para>Nothing here is cached. A transcript is per-session by construction, and a cached one
/// would be the same privacy failure as a stored one.</para>
/// </summary>
public static class AssistantEndpoints
{
    public static IEndpointRouteBuilder MapAssistantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/assistant")
            .WithTags("Assistant")
            .WithFolioProblems(ownerOnly: false)
            // SPEC 7.3: a token bucket, on the whole group. Every message may reach a paid model,
            // and a conversation is bursty - the bucket lets the burst through and the refill rate
            // caps the hour.
            .RequireRateLimiting(RateLimitPolicies.Assistant);

        group.MapPost("/conversations", async (StartConversationRequest r, ICurrentUser user,
            HttpContext http, ICommandHandler<StartConversationCommand, ConversationDto> h,
            CancellationToken ct) =>
        {
            NoStore(http);

            // The actor is passed when there is one, and the handler decides the face from it.
            // A caller cannot ask for the owner's copilot: that face is granted by ownership.
            var result = await h.Handle(
                new StartConversationCommand(r.PortfolioSlug, r.SessionKey, user.UserId), ct);

            return ApiResults.Created(result, dto => $"/api/v1/assistant/conversations/{dto.Id}");
        })
            .WithName("StartConversation")
            .Produces<ConversationDto>(StatusCodes.Status201Created)
            .WithSummary("The face is decided by who is asking, never by the caller.");

        var one = group.MapGroup("/conversations/{conversationId:guid}");

        one.MapGet("/", async (Guid conversationId, string sessionKey, HttpContext http,
            IQueryHandler<GetConversationQuery, ConversationDto> h, CancellationToken ct) =>
        {
            NoStore(http);
            return ApiResults.Ok(await h.Handle(new GetConversationQuery(conversationId, sessionKey), ct));
        })
            .WithName("GetConversation")
            .Produces<ConversationDto>(StatusCodes.Status200OK)
            .WithSummary("The session key is the authorization; a wrong one answers not-found.");

        one.MapPost("/messages", async (Guid conversationId, ConversationMessageRequest r,
            HttpContext http, ICommandHandler<SendMessageCommand, ConversationDto> h,
            CancellationToken ct) =>
        {
            NoStore(http);
            return ApiResults.Ok(await h.Handle(
                new SendMessageCommand(conversationId, r.SessionKey, r.Text), ct));
        })
            .WithName("SendAssistantMessage")
            .Produces<ConversationDto>(StatusCodes.Status200OK)
            .WithSummary("Records the question, the answer, and any action the assistant wants confirmed.");

        // SPEC §3.1's last line is "SSE streaming to the visitor". The answer is produced whole
        // by the responder and streamed here sentence by sentence as `answer` events, then the
        // citations, then any proposal, then `done`; a client that renders as events arrive
        // shows the reply as it would from a token stream, and the transcript is the same.
        one.MapPost("/messages/stream", async (Guid conversationId, ConversationMessageRequest r,
            HttpContext http, ICommandHandler<SendMessageCommand, ConversationDto> h,
            CancellationToken ct) =>
        {
            NoStore(http);
            var result = await h.Handle(new SendMessageCommand(conversationId, r.SessionKey, r.Text), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            http.Response.ContentType = "text/event-stream";
            http.Response.Headers["X-Accel-Buffering"] = "no";
            var dto = result.Value;
            var answer = dto.Turns.LastOrDefault(t => t.Role == "Assistant")?.Text ?? string.Empty;

            foreach (var sentence in Sentences(answer))
                await Event(http, "answer", JsonSerializer.Serialize(new { text = sentence }), ct);
            await Event(http, "citations", JsonSerializer.Serialize(dto.Citations ?? []), ct);
            if (dto.Pending is { } pending)
                await Event(http, "proposal", JsonSerializer.Serialize(pending, Json), ct);
            if (dto.Outcome is { } outcome)
                await Event(http, "outcome", JsonSerializer.Serialize(outcome, Json), ct);
            await Event(http, "done", JsonSerializer.Serialize(new { conversationId = dto.Id, turns = dto.Turns.Count }), ct);
            return Results.Empty;
        })
            .WithName("StreamAssistantMessage")
            .Produces(StatusCodes.Status200OK, contentType: "text/event-stream")
            .WithSummary("The same exchange as /messages, answered as server-sent events: "
                         + "`answer` per sentence, `citations`, `proposal` or `outcome`, then `done`.");

        one.MapPost("/confirm", async (Guid conversationId, ConversationActionRequest r,
            HttpContext http, ICommandHandler<ConfirmActionCommand, PendingActionDto> h,
            CancellationToken ct) =>
        {
            NoStore(http);
            return ApiResults.Ok(await h.Handle(new ConfirmActionCommand(conversationId, r.SessionKey), ct));
        })
            .WithName("ConfirmAssistantAction")
            .Produces<PendingActionDto>(StatusCodes.Status200OK)
            .WithSummary("Hands the action back to be run through the ordinary handler, not a second path.");

        one.MapPost("/reject", (Guid conversationId, ConversationActionRequest r, HttpContext http,
            ICommandHandler<RejectActionCommand, bool> h, CancellationToken ct) =>
        {
            NoStore(http);
            return h.SendNoContent(new RejectActionCommand(conversationId, r.SessionKey), ct);
        })
            .WithName("RejectAssistantAction")
            .Produces(StatusCodes.Status204NoContent);

        one.MapPost("/handoff", async (Guid conversationId, HandoffRequest r, HttpContext http,
            ICommandHandler<HandOffConversationCommand, Guid> h, CancellationToken ct) =>
        {
            NoStore(http);

            return ApiResults.Created(
                await h.Handle(new HandOffConversationCommand(conversationId, r.SessionKey, r.Name, r.Email, r.Message), ct),
                id => $"/api/v1/feedback/{id}");
        })
            .WithName("HandOffConversation")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("\"I'll pass this on\": the message and the tail of the transcript become a "
                         + "private note in the moderation queue, and the owner is told now.")
            .RequireRateLimiting(RateLimitPolicies.Feedback);

        one.MapDelete("/", (Guid conversationId, string sessionKey, HttpContext http,
            ICommandHandler<EndConversationCommand, bool> h, CancellationToken ct) =>
        {
            NoStore(http);
            return h.SendNoContent(new EndConversationCommand(conversationId, sessionKey), ct);
        })
            .WithName("EndConversation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Drops the transcript rather than archiving it.");

        // SPEC §3.2, §11: every conversation is kept and the owner can read it. Visitor
        // transcripts are anonymous by construction, so what the owner reads is what was asked
        // and answered, never who asked.
        var owner = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/assistant")
            .WithTags("Assistant").WithFolioProblems();

        owner.MapGet("/conversations", (Guid portfolioId, int? take, ICurrentUser user,
                IQueryHandler<ListConversationsQuery, IReadOnlyList<ConversationSummaryDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListConversationsQuery(actor, portfolioId, take ?? 50), ct)))
            .WithName("ListConversations")
            .Produces<IReadOnlyList<ConversationSummaryDto>>(StatusCodes.Status200OK)
            .WithSummary("The transcripts, newest activity first, with the first question of each.");

        owner.MapGet("/conversations/{conversationId:guid}", (Guid portfolioId, Guid conversationId, ICurrentUser user,
                IQueryHandler<ReadConversationQuery, ConversationDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ReadConversationQuery(actor, portfolioId, conversationId), ct)))
            .WithName("ReadConversation")
            .Produces<ConversationDto>(StatusCodes.Status200OK)
            .WithSummary("One transcript, whole, for the owner.");

        // The chips under the launcher: questions this portfolio can actually answer, derived
        // from what it holds. No model, nothing stored, cached like any public read - which is
        // why it sits outside the rate-limited group above.
        // ?lang= in the address, as on every public read, so the output cache keys on it.
        app.MapGet("/api/v1/public/portfolios/{slug}/assistant/suggestions", async (string slug, string? lang, HttpContext http,
                IQueryHandler<GetAssistantSuggestionsQuery, AssistantSuggestionsDto> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new GetAssistantSuggestionsQuery(slug, lang), ct), 300))
            .WithTags("Assistant")
            .CacheOutput(Folio.Api.Caching.NegativeCachePolicy.PolicyName)
            .WithName("AssistantSuggestions")
            .WithFolioProblems(ownerOnly: false)
            .Produces<AssistantSuggestionsDto>(StatusCodes.Status200OK)
            .WithSummary("Up to four openers the assistant can answer: the latest role, the latest piece, the availability, a second face.");

        return app;
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task Event(HttpContext http, string name, string data, CancellationToken ct)
    {
        await http.Response.WriteAsync($"event: {name}\ndata: {data}\n\n", ct);
        await http.Response.Body.FlushAsync(ct);
    }

    /// <summary>Sentence-sized pieces, so a long answer arrives as several events rather than one.</summary>
    private static IEnumerable<string> Sentences(string text)
    {
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is '.' or '!' or '?' && (i + 1 == text.Length || char.IsWhiteSpace(text[i + 1])))
            {
                yield return text[start..(i + 1)].Trim();
                start = i + 1;
            }
        }
        if (start < text.Length && text[start..].Trim() is { Length: not 0 } tail) yield return tail;
    }


    /// <summary>
    /// A transcript that a proxy kept would be exactly the record the session lifetime exists to
    /// prevent, so every route here says so explicitly rather than relying on the default.
    /// </summary>
    private static void NoStore(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
