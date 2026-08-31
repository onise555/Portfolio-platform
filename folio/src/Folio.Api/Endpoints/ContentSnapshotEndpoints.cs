using Folio.Api.Common;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Content;
using Folio.Application.Contracts;

namespace Folio.Api.Endpoints;

public static class ContentSnapshotEndpoints
{
    public static IEndpointRouteBuilder MapContentSnapshotEndpoints(this IEndpointRouteBuilder app)
    {
        // Owner-only throughout. A revision history says what somebody changed their mind about,
        // which is nobody else's business even when the published result is public.
        var history = app.MapGroup("/api/work/{workItemId:guid}/revisions")
            .WithTags("Revisions").WithFolioProblems();

        history.MapGet("/", (Guid workItemId, ICurrentUser user,
                IQueryHandler<ListWorkItemSnapshotsQuery, IReadOnlyList<ContentSnapshotDto>> h,
                CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListWorkItemSnapshotsQuery(actor, workItemId), ct)))
            .WithName("ListWorkItemRevisions")
            .WithSummary("Written on every publish that changed something; twenty kept, labelled ones forever.");

        history.MapPost("/{snapshotId:guid}/restore", (Guid workItemId, Guid snapshotId, ICurrentUser user,
                ICommandHandler<RollbackWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RollbackWorkItemCommand(actor, workItemId, snapshotId), ct)))
            .WithName("RestoreWorkItemRevision")
            .WithSummary("Content only: the slug, the state and the publication date are not undone.");

        history.MapPut("/{snapshotId:guid}/label", (Guid workItemId, Guid snapshotId, LabelRequest r,
                ICurrentUser user, ICommandHandler<RelabelContentSnapshotCommand, bool> h,
                CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RelabelContentSnapshotCommand(actor, snapshotId, r.Label), ct)))
            .WithName("LabelWorkItemRevision")
            .WithSummary("A label is what keeps a revision past the retention window.");

        return app;
    }
}
