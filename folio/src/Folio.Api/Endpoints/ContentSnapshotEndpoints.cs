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
            .Produces<IReadOnlyList<ContentSnapshotDto>>(StatusCodes.Status200OK)
            .WithSummary("Written on every publish that changed something; twenty kept, labelled ones forever.");

        history.MapPost("/{snapshotId:guid}/restore", (Guid workItemId, Guid snapshotId, ICurrentUser user,
                ICommandHandler<RollbackWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RollbackWorkItemCommand(actor, workItemId, snapshotId), ct)))
            .WithName("RestoreWorkItemRevision")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Content only: the slug, the state and the publication date are not undone.");

        history.MapPut("/{snapshotId:guid}/label", (Guid workItemId, Guid snapshotId, LabelRequest r,
                ICurrentUser user, ICommandHandler<RelabelContentSnapshotCommand, bool> h,
                CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RelabelContentSnapshotCommand(
                    actor, SnapshotParent.WorkItem, workItemId, snapshotId, r.Label), ct)))
            .WithName("LabelWorkItemRevision")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("A label is what keeps a revision past the retention window.");

        // BUILD-PLAN L8. A theme's history, because a bad palette changes every page at once and
        // the portfolio snapshot deliberately leaves the theme out of its own restore.
        var themeHistory = app.MapGroup("/api/v1/themes/{themeId:guid}/revisions")
            .WithTags("Revisions").WithFolioProblems();

        themeHistory.MapGet("/", (Guid themeId, ICurrentUser user,
                IQueryHandler<ListThemeSnapshotsQuery, IReadOnlyList<ContentSnapshotDto>> h,
                CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListThemeSnapshotsQuery(actor, themeId), ct)))
            .WithName("ListThemeRevisions")
            .Produces<IReadOnlyList<ContentSnapshotDto>>(StatusCodes.Status200OK);

        themeHistory.MapPost("/{snapshotId:guid}/restore", (Guid themeId, Guid snapshotId,
                ICurrentUser user, ICommandHandler<RollbackThemeCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RollbackThemeCommand(actor, themeId, snapshotId), ct)))
            .WithName("RestoreThemeRevision")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Puts a palette, its typography and its scales back. Applied through the "
                         + "theme's own rules, so a restore cannot reinstate a contrast failure.");

        themeHistory.MapPut("/{snapshotId:guid}/label", (Guid themeId, Guid snapshotId, LabelRequest r,
                ICurrentUser user, ICommandHandler<RelabelContentSnapshotCommand, bool> h,
                CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RelabelContentSnapshotCommand(
                    actor, SnapshotParent.Theme, themeId, snapshotId, r.Label), ct)))
            .WithName("LabelThemeRevision")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The palette that worked, named so the retention window cannot take it.");

        var portfolioHistory = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/revisions")
            .WithTags("Revisions").WithFolioProblems();

        portfolioHistory.MapGet("/", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListPortfolioSnapshotsQuery, IReadOnlyList<ContentSnapshotDto>> h,
                CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListPortfolioSnapshotsQuery(actor, portfolioId), ct)))
            .WithName("ListPortfolioRevisions")
            .Produces<IReadOnlyList<ContentSnapshotDto>>(StatusCodes.Status200OK);

        portfolioHistory.MapPost("/{snapshotId:guid}/restore", (Guid portfolioId, Guid snapshotId,
                ICurrentUser user, ICommandHandler<RollbackPortfolioCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RollbackPortfolioCommand(actor, portfolioId, snapshotId), ct)))
            .WithName("RestorePortfolioRevision")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Content only: the slug, the publication state and the theme are not undone.");

        portfolioHistory.MapPut("/{snapshotId:guid}/label", (Guid portfolioId, Guid snapshotId,
                LabelRequest r, ICurrentUser user,
                ICommandHandler<RelabelContentSnapshotCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RelabelContentSnapshotCommand(
                    actor, SnapshotParent.Portfolio, portfolioId, snapshotId, r.Label), ct)))
            .WithName("LabelPortfolioRevision")
            .Produces(StatusCodes.Status204NoContent);

        return app;
    }
}
