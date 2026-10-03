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
            .WithFolioProblems(ownerOnly: false);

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
            .RequireRateLimiting(RateLimitPolicies.PublicWrite);

        one.MapDelete("/", (Guid conversationId, string sessionKey, HttpContext http,
            ICommandHandler<EndConversationCommand, bool> h, CancellationToken ct) =>
        {
            NoStore(http);
            return h.SendNoContent(new EndConversationCommand(conversationId, sessionKey), ct);
        })
            .WithName("EndConversation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Drops the transcript rather than archiving it.");

        return app;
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
