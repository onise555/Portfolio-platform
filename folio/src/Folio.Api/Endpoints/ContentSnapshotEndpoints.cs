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
        var history = app.MapGroup("/api/v1/work/{workItemId:guid}/revisions")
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

        var portfolioHistory = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/revisions")
            .WithTags("Revisions").WithFolioProblems();

        portfolioHistory.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListPortfolioSnapshotsQuery, IReadOnlyList<ContentSnapshotDto>> h,
                CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListPortfolioSnapshotsQuery(actor, portfolioId), ct)))
            .WithName("ListPortfolioRevisions");

        portfolioHistory.MapPost("/{snapshotId:guid}/restore", (Guid portfolioId, Guid snapshotId,
                ICurrentUser user, ICommandHandler<RollbackPortfolioCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RollbackPortfolioCommand(actor, portfolioId, snapshotId), ct)))
            .WithName("RestorePortfolioRevision")
            .WithSummary("Content only: the slug, the publication state and the theme are not undone.");

        portfolioHistory.MapPut("/{snapshotId:guid}/label", (Guid portfolioId, Guid snapshotId,
                LabelRequest r, ICurrentUser user,
                ICommandHandler<RelabelContentSnapshotCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RelabelContentSnapshotCommand(actor, snapshotId, r.Label), ct)))
            .WithName("LabelPortfolioRevision");

        return app;
    }
}
