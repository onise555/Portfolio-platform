using Folio.Api.Common;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Audit;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Outbox;
using Folio.Application.Taxonomy;

namespace Folio.Api.Endpoints;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapTagEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/tags").WithTags("Taxonomy").WithFolioProblems();

        MapTagUpkeep(group);

        group.MapGet("/", (IQueryHandler<ListTagsQuery, IReadOnlyList<TagDto>> h, CancellationToken ct) =>
                h.Ask(new ListTagsQuery(), ct))
            .WithName("ListTags")
            .Produces<IReadOnlyList<TagDto>>(StatusCodes.Status200OK);

        group.MapGet("/{tagId:guid}", (Guid tagId,
                IQueryHandler<GetTagQuery, TagDto> h, CancellationToken ct) =>
                h.Ask(new GetTagQuery(tagId), ct))
            .WithName("GetTag")
            .Produces<TagDto>(StatusCodes.Status200OK);

        group.MapPost("/", async (TagRequest r, ICurrentUser user,
            ICommandHandler<CreateTagCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(await h.Handle(new CreateTagCommand(actor, r.Name, r.Slug), ct),
                id => $"/api/v1/tags/{id}");
        }).WithName("CreateTag")
        .Produces<Guid>(StatusCodes.Status201Created);

        group.MapPut("/{tagId:guid}", (Guid tagId, TagRequest r, ICurrentUser user,
                ICommandHandler<UpdateTagCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateTagCommand(actor, tagId, r.Name, r.Slug, r.Order), ct)))
            .WithName("UpdateTag")
            .Produces(StatusCodes.Status204NoContent);

        group.MapDelete("/{tagId:guid}", (Guid tagId, ICurrentUser user,
                ICommandHandler<DeleteTagCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteTagCommand(actor, tagId), ct)))
            .WithName("DeleteTag")
            .Produces(StatusCodes.Status204NoContent);

        return app;
    }

    /// <summary>
    /// Keeping the tags tidy: their order, where each is used and how often, and folding a
    /// duplicate into the tag it repeats. The same routes every kind of vocabulary has.
    /// </summary>
    private static void MapTagUpkeep(RouteGroupBuilder group)
    {
        // Where the entry is used, and folding it into the entry it duplicates. The same two
        // routes on every kind of vocabulary, written out per kind so each keeps its own id name.
        group.MapPut("/order", (TaxonomyOrderRequest r, ICurrentUser user,
                ICommandHandler<ReorderTagsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReorderTagsCommand(actor, r.Ids ?? Array.Empty<Guid>()), ct)))
            .WithName("ReorderTags")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Every tag exactly once, in the order they should appear.");

        group.MapGet("/usage-counts", (ICurrentUser user,
                IQueryHandler<CountTaxonomyUsagesQuery, IReadOnlyList<UsageCountDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new CountTaxonomyUsagesQuery(actor, ReferencedResource.Tag), ct)))
            .WithName("CountTagUsages")
            .Produces<IReadOnlyList<UsageCountDto>>(StatusCodes.Status200OK)
            .WithSummary("How many places hold each tag, every one once: [{id, places}], the bin included. "
                         + "Each number is the length of that entry's /usages list.");

        group.MapGet("/{tagId:guid}/usages", (Guid tagId, ICurrentUser user,
                IQueryHandler<ListTaxonomyUsagesQuery, IReadOnlyList<UsageDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListTaxonomyUsagesQuery(actor, ReferencedResource.Tag, tagId), ct)))
            .WithName("ListTagUsages")
            .Produces<IReadOnlyList<UsageDto>>(StatusCodes.Status200OK)
            .WithSummary("Where the entry is used: [{kind, id, title, field}], the bin included.");

        group.MapPost("/{tagId:guid}/merge", (Guid tagId, MergeTaxonomyRequest r, ICurrentUser user,
                ICommandHandler<MergeTaxonomyCommand, TaxonomyMergeDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new MergeTaxonomyCommand(actor, ReferencedResource.Tag, tagId, r.IntoId), ct)))
            .WithName("MergeTag")
            .Produces<TaxonomyMergeDto>(StatusCodes.Status200OK)
            .WithSummary("Repoints every holder to intoId (order kept, duplicates dropped), then deletes this "
                         + "entry, in one transaction. Same kind only; never into itself.");
    }

    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/audit", (string? entityType, string? entityId, int? page, int? size, ICurrentUser user,
                IQueryHandler<ListAuditQuery, Page<AuditEntryDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListAuditQuery(actor, entityType, entityId, page, size), ct)))
            .WithTags("Admin")
            .WithFolioProblems()
            .WithName("ListAudit")
            .Produces<Page<AuditEntryDto>>(StatusCodes.Status200OK)
            .WithSummary("Every create, update and delete, recorded automatically from the change tracker.");

        return app;
    }

    public static IEndpointRouteBuilder MapOutboxEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/outbox", (string? view, int? page, int? size, ICurrentUser user,
                IQueryHandler<ListOutboxQuery, Page<OutboxMessageDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListOutboxQuery(actor, view, page, size), ct)))
            .WithTags("Admin")
            .WithFolioProblems()
            .WithName("ListOutbox")
            .Produces<Page<OutboxMessageDto>>(StatusCodes.Status200OK)
            .WithSummary("What is queued, what failed and why — owner-only, because payloads carry tokens.");

        app.MapPost("/api/v1/outbox/{messageId:guid}/retry", (Guid messageId, ICurrentUser user,
                ICommandHandler<RetryOutboxMessageCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RetryOutboxMessageCommand(actor, messageId), ct)))
            .WithTags("Admin")
            .WithFolioProblems()
            .WithName("RetryOutboxMessage")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Releases a parked message, or makes a waiting one due now. A delivered one "
                         + "is refused: sending it again would send it twice.");

        return app;
    }
}
