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
        var pub = app.MapGroup("/api/v1/public/portfolios/{portfolioSlug}/threads")
            .CacheOutput(Folio.Api.Caching.NegativeCachePolicy.PolicyName)
            .WithTags("Threads (public)").WithFolioProblems(ownerOnly: false);

        pub.MapGet("/", async (string portfolioSlug, string? lang, HttpContext http,
                IQueryHandler<ListThreadsQuery, IReadOnlyList<ThreadDto>> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new ListThreadsQuery(portfolioSlug, lang), ct)))
            .WithName("ListThreads")
            .Produces<IReadOnlyList<ThreadDto>>(StatusCodes.Status200OK)
            .WithSummary("The throughlines of a published portfolio, in their own order.");

        pub.MapGet("/{threadSlug}", async (string portfolioSlug, string threadSlug, string? lang, HttpContext http,
                IQueryHandler<GetThreadQuery, ThreadDto> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new GetThreadQuery(portfolioSlug, threadSlug, lang), ct)))
            .WithName("GetThread")
            .Produces<ThreadDto>(StatusCodes.Status200OK)
            .WithSummary("One throughline and its evidence — the page a link to an argument opens.");

        var owned = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/threads")
            .WithTags("Threads").WithFolioProblems();

        owned.MapPost("/", async (Guid portfolioId, ThreadRequest r, ICurrentUser user,
            ICommandHandler<CreateThreadCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(
                await h.Handle(new CreateThreadCommand(actor, portfolioId, r.Slug, r.Title, r.Claim, r.Order,
                    r.Evidence ?? Array.Empty<ThreadEvidenceDto>()), ct),
                id => $"/api/v1/threads/{id}");
        })
            .WithName("CreateThread")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("Refused as thread.single_discipline unless the evidence spans two practices.");

        owned.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListOwnerThreadsQuery, IReadOnlyList<ThreadDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListOwnerThreadsQuery(actor, portfolioId), ct)))
            .WithName("ListOwnerThreads")
            .Produces<IReadOnlyList<ThreadDto>>(StatusCodes.Status200OK)
            .WithSummary("Every throughline, before the portfolio is published too, evidence as cards drafts included.");

        var one = app.MapGroup("/api/v1/threads/{threadId:guid}").WithTags("Threads").WithFolioProblems();

        one.MapGet("/", (Guid threadId, ICurrentUser user,
                IQueryHandler<ReadThreadQuery, ThreadDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ReadThreadQuery(actor, threadId), ct)))
            .WithName("ReadThread")
            .Produces<ThreadDto>(StatusCodes.Status200OK)
            .WithSummary("One throughline as its owner sees it.");

        one.MapGet("/translations", (Guid threadId, ICurrentUser user,
                IQueryHandler<ListThreadTranslationsQuery, IReadOnlyList<ThreadTranslationDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListThreadTranslationsQuery(actor, threadId), ct)))
            .WithName("ListThreadTranslations")
            .Produces<IReadOnlyList<ThreadTranslationDto>>(StatusCodes.Status200OK);

        one.MapPut("/", (Guid threadId, ThreadRequest r, ICurrentUser user,
                ICommandHandler<UpdateThreadCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new UpdateThreadCommand(actor, threadId, r.Slug, r.Title, r.Claim, r.Order,
                    r.Evidence ?? Array.Empty<ThreadEvidenceDto>()), ct)))
            .WithName("UpdateThread")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The whole thread, evidence included: a partial edit could pass through "
                         + "a one-discipline state the type is not allowed to be in.");

        // SPEC 19: the title and claim in another language.
        one.MapPut("/translations/{language}", (Guid threadId, string language, ThreadTranslationRequest r,
                ICurrentUser user, ICommandHandler<SetThreadTranslationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SetThreadTranslationCommand(actor, threadId, language, r.Title, r.Claim), ct)))
            .WithName("SetThreadTranslation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Upsert: translating again replaces the previous version. The portfolio's own language is refused.");

        one.MapDelete("/translations/{language}", (Guid threadId, string language, ICurrentUser user,
                ICommandHandler<RemoveThreadTranslationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RemoveThreadTranslationCommand(actor, threadId, language), ct)))
            .WithName("RemoveThreadTranslation")
            .Produces(StatusCodes.Status204NoContent);

        one.MapDelete("/", (Guid threadId, ICurrentUser user,
                ICommandHandler<DeleteThreadCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteThreadCommand(actor, threadId), ct)))
            .WithName("DeleteThread")
            .Produces(StatusCodes.Status204NoContent);

        return app;
    }
}
