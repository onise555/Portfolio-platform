using Folio.Api.Common;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Work;

namespace Folio.Api.Endpoints;

public static class WorkEndpoints
{
    public static IEndpointRouteBuilder MapWorkEndpoints(this IEndpointRouteBuilder app)
    {
        var pub = app.MapGroup("/api/public/portfolios/{portfolioSlug}/work").WithTags("Work (public)").WithFolioProblems(ownerOnly: false);

        pub.MapGet("/", async (string portfolioSlug, string? filter, int? page, int? size, HttpContext http,
                IQueryHandler<ListPublishedWorkQuery, Page<WorkItemSummaryDto>> h, CancellationToken ct) =>
            CachedResults.Public(http,
                await h.Handle(new ListPublishedWorkQuery(portfolioSlug, filter ?? "All", page, size), ct)))
            .WithName("ListPublishedWork");

        pub.MapGet("/{workSlug}", async (string portfolioSlug, string workSlug, HttpContext http,
                IQueryHandler<GetPublishedWorkItemQuery, WorkItemDto> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(new GetPublishedWorkItemQuery(portfolioSlug, workSlug), ct)))
            .WithName("GetPublishedWorkItem");

        var scoped = app.MapGroup("/api/portfolios/{portfolioId:guid}/work").WithTags("Work").WithFolioProblems();

        scoped.MapGet("/", (Guid portfolioId, string? filter, int? page, int? size, ICurrentUser user,
                IQueryHandler<ListWorkItemsQuery, Page<WorkItemSummaryDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListWorkItemsQuery(actor, portfolioId, filter ?? "All", page, size), ct)))
            .WithName("ListWorkItems");

        scoped.MapPost("/software", async (Guid portfolioId, CreateSoftwareProjectRequest r, ICurrentUser user,
            ICommandHandler<CreateSoftwareProjectCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new CreateSoftwareProjectCommand(actor, portfolioId, r.Title, r.Summary,
                r.Slug, r.Start, r.End, r.RepositoryUrl, r.LiveUrl,
                r.TechnologyIds ?? Array.Empty<Guid>()), ct);
            return ApiResults.Created(result, id => $"/api/work/{id}");
        }).WithName("CreateSoftwareProject");

        scoped.MapPost("/media", async (Guid portfolioId, CreateMediaProductionRequest r, ICurrentUser user,
            ICommandHandler<CreateMediaProductionCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new CreateMediaProductionCommand(actor, portfolioId, r.Title, r.Summary,
                r.Slug, r.Start, r.End, r.VideoId, r.DurationSeconds, r.Role, r.Client,
                r.ToolIds ?? Array.Empty<Guid>()), ct);
            return ApiResults.Created(result, id => $"/api/work/{id}");
        }).WithName("CreateMediaProduction");

        scoped.MapPost("/design", async (Guid portfolioId, CreateDesignWorkRequest r, ICurrentUser user,
            ICommandHandler<CreateDesignWorkCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new CreateDesignWorkCommand(actor, portfolioId, r.Title, r.Summary,
                r.Slug, r.Start, r.End, r.Discipline, r.GalleryIds ?? Array.Empty<Guid>(), r.Client,
                r.ToolIds ?? Array.Empty<Guid>()), ct);
            return ApiResults.Created(result, id => $"/api/work/{id}");
        }).WithName("CreateDesignWork");

        var item = app.MapGroup("/api/work/{workItemId:guid}").WithTags("Work").WithFolioProblems();

        item.MapGet("/", (Guid workItemId, ICurrentUser user,
                IQueryHandler<GetWorkItemByIdQuery, WorkItemDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetWorkItemByIdQuery(actor, workItemId), ct)))
            .WithName("GetWorkItem");

        item.MapPut("/", (Guid workItemId, UpdateWorkBasicsRequest r, ICurrentUser user,
                ICommandHandler<UpdateWorkItemBasicsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateWorkItemBasicsCommand(actor, workItemId, r.Title, r.Summary, r.Start, r.End), ct)))
            .WithName("UpdateWorkItemBasics");

        item.MapPut("/slug", (Guid workItemId, ChangeSlugRequest r, ICurrentUser user,
                ICommandHandler<ChangeWorkItemSlugCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ChangeWorkItemSlugCommand(actor, workItemId, r.Slug), ct)))
            .WithName("ChangeWorkItemSlug");

        item.MapPut("/seo", (Guid workItemId, SeoRequest r, ICurrentUser user,
                ICommandHandler<UpdateWorkItemSeoCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateWorkItemSeoCommand(actor, workItemId, r.MetaTitle, r.MetaDescription), ct)))
            .WithName("UpdateWorkItemSeo");

        item.MapPut("/cover", (Guid workItemId, SetCoverRequest r, ICurrentUser user,
                ICommandHandler<SetWorkItemCoverCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetWorkItemCoverCommand(actor, workItemId, r.MediaId), ct)))
            .WithName("SetWorkItemCover");

        item.MapPut("/blocks", (Guid workItemId, ReplaceBlocksRequest r, ICurrentUser user,
                ICommandHandler<ReplaceWorkItemBlocksCommand, int> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new ReplaceWorkItemBlocksCommand(actor, workItemId, r.Blocks), ct)))
            .WithName("ReplaceWorkItemBlocks")
            .WithSummary("Order comes from array position, so reordering is just a re-send.");

        item.MapPost("/blocks", (Guid workItemId, AppendBlockRequest r, ICurrentUser user,
                ICommandHandler<AppendWorkItemBlockCommand, int> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new AppendWorkItemBlockCommand(actor, workItemId, r.Block), ct)))
            .WithName("AppendWorkItemBlock")
            .WithSummary("Appends one block; returns the new block count.");

        item.MapDelete("/blocks/{blockId:guid}", (Guid workItemId, Guid blockId, ICurrentUser user,
                ICommandHandler<RemoveWorkItemBlockCommand, int> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new RemoveWorkItemBlockCommand(actor, workItemId, blockId), ct)))
            .WithName("RemoveWorkItemBlock")
            .WithSummary("Removes one block and closes the gap; returns the new block count.");

        item.MapPut("/layout", (Guid workItemId, SetLayoutRequest r, ICurrentUser user,
                ICommandHandler<SetWorkItemLayoutCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetWorkItemLayoutCommand(actor, workItemId, r.Layout), ct)))
            .WithName("SetWorkItemLayout")
            .WithSummary("null clears the override and the preset takes over.");

        item.MapPut("/tags", (Guid workItemId, TagsRequest r, ICurrentUser user,
                ICommandHandler<ReplaceWorkItemTagsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplaceWorkItemTagsCommand(actor, workItemId, r.TagIds), ct)))
            .WithName("ReplaceWorkItemTags");

        item.MapPut("/software", (Guid workItemId, UpdateSoftwareRequest r, ICurrentUser user,
                ICommandHandler<UpdateSoftwareProjectCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateSoftwareProjectCommand(actor, workItemId, r.RepositoryUrl, r.LiveUrl, r.TechnologyIds ?? Array.Empty<Guid>()), ct)))
            .WithName("UpdateSoftwareProject");

        item.MapPut("/media", (Guid workItemId, UpdateMediaRequest r, ICurrentUser user,
                ICommandHandler<UpdateMediaProductionCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateMediaProductionCommand(actor, workItemId, r.VideoId, r.DurationSeconds, r.Role, r.Client, r.ToolIds ?? Array.Empty<Guid>()), ct)))
            .WithName("UpdateMediaProduction");

        item.MapPut("/design", (Guid workItemId, UpdateDesignRequest r, ICurrentUser user,
                ICommandHandler<UpdateDesignWorkCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateDesignWorkCommand(actor, workItemId, r.Discipline, r.GalleryIds ?? Array.Empty<Guid>(), r.Client, r.ToolIds ?? Array.Empty<Guid>()), ct)))
            .WithName("UpdateDesignWork");

        item.MapPost("/publish", (Guid workItemId, ICurrentUser user,
                ICommandHandler<PublishWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new PublishWorkItemCommand(actor, workItemId), ct)))
            .WithName("PublishWorkItem")
            .WithSummary("Needs a cover image and at least one content block.");

        item.MapPost("/unpublish", (Guid workItemId, ICurrentUser user,
                ICommandHandler<UnpublishWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UnpublishWorkItemCommand(actor, workItemId), ct)))
            .WithName("UnpublishWorkItem");

        item.MapPost("/archive", (Guid workItemId, ICurrentUser user,
                ICommandHandler<ArchiveWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ArchiveWorkItemCommand(actor, workItemId), ct)))
            .WithName("ArchiveWorkItem");

        item.MapDelete("/", (Guid workItemId, ICurrentUser user,
                ICommandHandler<DeleteWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteWorkItemCommand(actor, workItemId), ct)))
            .WithName("DeleteWorkItem");

        return app;
    }
}
