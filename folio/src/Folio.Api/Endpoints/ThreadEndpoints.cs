using Folio.Api.Common;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Threads;

namespace Folio.Api.Endpoints;

public static class ThreadEndpoints
{
    public static IEndpointRouteBuilder MapThreadEndpoints(this IEndpointRouteBuilder app)
    {
        // Reading is public and writing is not. The throughline page is the argument the
        // portfolio makes about the person, so it has to be readable without an account; asserting
        // it is the owner's alone.
        var pub = app.MapGroup("/api/public/portfolios/{portfolioSlug}/threads")
            .WithTags("Threads (public)").WithFolioProblems(ownerOnly: false);

        pub.MapGet("/", async (string portfolioSlug, HttpContext http,
                IQueryHandler<ListThreadsQuery, IReadOnlyList<ThreadDto>> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new ListThreadsQuery(portfolioSlug), ct)))
            .WithName("ListThreads")
            .WithSummary("The throughlines of a published portfolio, in their own order.");

        var owned = app.MapGroup("/api/portfolios/{portfolioId:guid}/threads")
            .WithTags("Threads").WithFolioProblems();

        owned.MapPost("/", async (Guid portfolioId, ThreadRequest r, ICurrentUser user,
            ICommandHandler<CreateThreadCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(
                await h.Handle(new CreateThreadCommand(actor, portfolioId, r.Title, r.Claim, r.Order,
                    r.Evidence ?? Array.Empty<ThreadEvidenceDto>()), ct),
                id => $"/api/threads/{id}");
        })
            .WithName("CreateThread")
            .WithSummary("Refused as thread.single_discipline unless the evidence spans two practices.");

        var one = app.MapGroup("/api/threads/{threadId:guid}").WithTags("Threads").WithFolioProblems();

        one.MapPut("/", (Guid threadId, ThreadRequest r, ICurrentUser user,
                ICommandHandler<UpdateThreadCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new UpdateThreadCommand(actor, threadId, r.Title, r.Claim, r.Order,
                    r.Evidence ?? Array.Empty<ThreadEvidenceDto>()), ct)))
            .WithName("UpdateThread")
            .WithSummary("The whole thread, evidence included: a partial edit could pass through "
                         + "a one-discipline state the type is not allowed to be in.");

        one.MapDelete("/", (Guid threadId, ICurrentUser user,
                ICommandHandler<DeleteThreadCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteThreadCommand(actor, threadId), ct)))
            .WithName("DeleteThread");

        return app;
    }
}
