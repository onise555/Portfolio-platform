using Folio.Api.Common;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Audit;
using Folio.Application.Outbox;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Taxonomy;

namespace Folio.Api.Endpoints;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapTagEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tags").WithTags("Taxonomy").WithFolioProblems();

        group.MapGet("/", (IQueryHandler<ListTagsQuery, IReadOnlyList<TagDto>> h, CancellationToken ct) =>
                h.Ask(new ListTagsQuery(), ct))
            .WithName("ListTags");

        group.MapGet("/{tagId:guid}", (Guid tagId,
                IQueryHandler<GetTagQuery, TagDto> h, CancellationToken ct) =>
                h.Ask(new GetTagQuery(tagId), ct))
            .WithName("GetTag");

        group.MapPost("/", async (TagRequest r, ICurrentUser user,
            ICommandHandler<CreateTagCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(await h.Handle(new CreateTagCommand(actor, r.Name, r.Slug), ct),
                id => $"/api/tags/{id}");
        }).WithName("CreateTag");

        group.MapPut("/{tagId:guid}", (Guid tagId, TagRequest r, ICurrentUser user,
                ICommandHandler<UpdateTagCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateTagCommand(actor, tagId, r.Name, r.Slug), ct)))
            .WithName("UpdateTag");

        group.MapDelete("/{tagId:guid}", (Guid tagId, ICurrentUser user,
                ICommandHandler<DeleteTagCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteTagCommand(actor, tagId), ct)))
            .WithName("DeleteTag");

        return app;
    }

    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/audit", (string? entityType, string? entityId, int? page, int? size, ICurrentUser user,
                IQueryHandler<ListAuditQuery, Page<AuditEntryDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListAuditQuery(actor, entityType, entityId, page, size), ct)))
            .WithTags("Admin")
            .WithFolioProblems()
            .WithName("ListAudit")
            .WithSummary("Every create, update and delete, recorded automatically from the change tracker.");

        return app;
    }

    public static IEndpointRouteBuilder MapOutboxEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/outbox", (bool? pendingOnly, int? page, int? size, ICurrentUser user,
                IQueryHandler<ListOutboxQuery, Page<OutboxMessageDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListOutboxQuery(actor, pendingOnly ?? true, page, size), ct)))
            .WithTags("Admin")
            .WithFolioProblems()
            .WithName("ListOutbox")
            .WithSummary("What is queued, what failed and why — owner-only, because payloads carry tokens.");

        return app;
    }
}
