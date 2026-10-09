using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Content;
using Folio.Application.Contracts;
using Folio.Application.Sharing;
using Folio.Application.Work;

namespace Folio.Api.Endpoints;

public static class WorkEndpoints
{
    public static IEndpointRouteBuilder MapWorkEndpoints(this IEndpointRouteBuilder app)
    {
        var pub = app.MapGroup("/api/v1/public/portfolios/{portfolioSlug}/work").WithTags("Work (public)").WithFolioProblems(ownerOnly: false)
            .CacheOutput(Folio.Api.Caching.NegativeCachePolicy.PolicyName);

        pub.MapGet("/", async (string portfolioSlug, string? facets, string? disciplines, string? tags,
                int? page, int? size, string? lang, HttpContext http,
                IQueryHandler<ListPublishedWorkQuery, Page<WorkItemSummaryDto>> h, CancellationToken ct) =>
            CachedResults.Public(http,
                await h.Handle(
                    new ListPublishedWorkQuery(portfolioSlug, facets, disciplines, tags, page, size, lang), ct)))
            .WithName("ListPublishedWork")
            .Produces<Page<WorkItemSummaryDto>>(StatusCodes.Status200OK)
            .WithSummary("Filter with ?facets=game,sequence&disciplines=<id>&tags=<id>, narrow with "
                         + "?state=Draft|Published|Archived and ?q=<words in the title or summary>; omitted means unfiltered.");

        pub.MapGet("/{workSlug}", async (string portfolioSlug, string workSlug, string? lang,
            HttpContext http,
            IQueryHandler<GetPublishedWorkItemQuery, PublicWorkItemResult> h, CancellationToken ct) =>
        {
            var result = await h.Handle(new GetPublishedWorkItemQuery(portfolioSlug, workSlug, lang), ct);
            if (result.IsFailure) return ApiResults.Problem(result.Error);

            // A renamed case study answers 301, not 404 - the same rule the portfolio read has
            // always kept, and the one this route was missing. A link somebody already sent is
            // the reason the redirect history is written at all.
            return result.Value.MovedToSlug is { } moved
                ? Results.Redirect($"/api/v1/public/portfolios/{portfolioSlug}/work/{moved}", permanent: true)
                : CachedResults.Public(http, Folio.Domain.Common.Result<WorkItemDto>.Ok(result.Value.Item!));
        })
            .WithName("GetPublishedWorkItem")
            .Produces<WorkItemDto>(StatusCodes.Status200OK)
            .WithSummary("Drafts answer 404; binned or archived items answer 410; renamed slugs "
                         + "answer 301. ?lang=ka returns the "
                         + "translation if the item has one, and the language it was written in "
                         + "if it does not - which is the address the sitemap's hreflang names.");

        // BUILD-PLAN A12. Stable where the page/size list is not: publishing while somebody is
        // reading cannot make the next page repeat or skip an item.
        pub.MapGet("/cursor", async (string portfolioSlug, string? facets, string? disciplines,
                string? tags, string? cursor, int? size, string? lang, HttpContext http,
                IQueryHandler<ListPublishedWorkByCursorQuery, CursorPage<WorkItemSummaryDto>> h,
                CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(
                new ListPublishedWorkByCursorQuery(
                    portfolioSlug, facets, disciplines, tags, cursor, size, lang), ct)))
            .WithName("ListPublishedWorkByCursor")
            .Produces<CursorPage<WorkItemSummaryDto>>(StatusCodes.Status200OK)
            .WithSummary("nextCursor is null on the last page - no total needed to know when to stop.");

        // ARCHITECTURE 02.3. Public and cached: it changes when work is published, not per read.
        pub.MapGet("/{workSlug}/related", async (string portfolioSlug, string workSlug,
                int? limit, string? lang, HttpContext http,
                IQueryHandler<RelatedWorkQuery, IReadOnlyList<RelatedWorkDto>> h,
                CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(
                new RelatedWorkQuery(portfolioSlug, workSlug, limit, lang), ct)))
            .WithName("GetRelatedWork")
            .Produces<IReadOnlyList<RelatedWorkDto>>(StatusCodes.Status200OK)
            .WithSummary("Inverted similarity: a different discipline is rewarded, and at least "
                         + "one result comes from one when any exists.");

        // BUILD-PLAN U8, specified in ARCHITECTURE 03. The board, the systems and the build each
        // get their own request, because the case study stopped carrying them: sixty panels with
        // sluglines, action, dialogue, camera notes and two media ids apiece roughly doubled every
        // film page for a view most readers never open. All three are public and cached for the
        // same reason the page is - they change when the item is published, not per read.

        pub.MapGet("/{workSlug}/panels", async (string portfolioSlug, string workSlug,
                int? page, int? size, HttpContext http,
                IQueryHandler<GetWorkPanelsQuery, Page<PanelDto>> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(
                new GetWorkPanelsQuery(portfolioSlug, workSlug, page, size), ct)))
            .WithName("GetWorkPanels")
            .Produces<Page<PanelDto>>(StatusCodes.Status200OK)
            .WithSummary("A storyboard's panels, 24 to a page. An item with no board answers an "
                         + "empty page: the page exists, there is simply nothing on it.");

        pub.MapGet("/{workSlug}/systems", async (string portfolioSlug, string workSlug,
                HttpContext http,
                IQueryHandler<GetWorkSystemsQuery, IReadOnlyList<SystemNoteDto>> h,
                CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(
                new GetWorkSystemsQuery(portfolioSlug, workSlug), ct)))
            .WithName("GetWorkSystems")
            .Produces<IReadOnlyList<SystemNoteDto>>(StatusCodes.Status200OK)
            .WithSummary("A game's system notes in full - problem, approach, snippet and clip. "
                         + "The case study carries only their names.");

        pub.MapGet("/{workSlug}/play", async (string portfolioSlug, string workSlug,
                HttpContext http,
                IQueryHandler<GetWorkPlayQuery, PlayableDto> h, CancellationToken ct) =>
            CachedResults.Public(http, await h.Handle(
                new GetWorkPlayQuery(portfolioSlug, workSlug), ct)))
            .WithName("GetWorkPlayable")
            .Produces<PlayableDto>(StatusCodes.Status200OK)
            .WithSummary("What it takes to play it. Answers not-found for a case study that is "
                         + "not a game, rather than an empty playable that reads as a broken one.");

        var scoped = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/work").WithTags("Work").WithFolioProblems();

        scoped.MapGet("/bin", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListBinnedWorkQuery, IReadOnlyList<WorkItemSummaryDto>> h,
                CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListBinnedWorkQuery(actor, portfolioId), ct)))
            .WithName("ListBinnedWork")
            .Produces<IReadOnlyList<WorkItemSummaryDto>>(StatusCodes.Status200OK)
            .WithSummary("What is in the bin, newest first. Without this a restore is a route "
                         + "nobody can find the id for.");

        scoped.MapGet("/", (Guid portfolioId, string? facets, string? disciplines, string? tags,
                int? page, int? size, string? state, string? q, string? sort, ICurrentUser user,
                IQueryHandler<ListWorkItemsQuery, Page<OwnerWorkItemSummaryDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(
                new ListWorkItemsQuery(actor, portfolioId, facets, disciplines, tags, page, size, state, q, sort), ct)))
            .WithName("ListWorkItems")
            .Produces<Page<OwnerWorkItemSummaryDto>>(StatusCodes.Status200OK)
            .WithSummary("Filter with ?facets=game,sequence&disciplines=<id>&tags=<id>; omitted means unfiltered. "
                         + "?sort=updated lists the most recently changed first; the default is by publication.");

        scoped.MapPost("/", async (Guid portfolioId, CreateWorkItemRequest r, ICurrentUser user,
            ICommandHandler<CreateWorkItemCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new CreateWorkItemCommand(actor, portfolioId, r.Title, r.Summary,
                r.Slug, r.Start, r.End, r.DisciplineIds ?? Array.Empty<Guid>()), ct);
            return ApiResults.Created(result, id => $"/api/v1/work/{id}");
        })
            .WithName("CreateWorkItem")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("Creates the item; facets are attached afterwards, one call each.");

        // SPEC 3.5: a repository address in, a draft of the piece out; the owner's yes creates it
        // through the same three commands a hand-made piece goes through.
        scoped.MapPost("/from-repository", (Guid portfolioId, RepositoryDraftRequest r, ICurrentUser user,
                ICommandHandler<DraftFromRepositoryCommand, RepositoryDraftDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new DraftFromRepositoryCommand(actor, portfolioId, r.RepositoryUrl), ct)))
            .WithName("DraftWorkFromRepository")
            .Produces<RepositoryDraftDto>(StatusCodes.Status200OK)
            .WithSummary("Reads a GitHub repository into a draft: title, summary, stack, README as the body. Nothing is created.");

        scoped.MapPost("/from-repository/confirm", async (Guid portfolioId, ConfirmRepositoryDraftRequest r, ICurrentUser user,
            ICommandHandler<ConfirmRepositoryDraftCommand, RepositoryImportResultDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new ConfirmRepositoryDraftCommand(actor, portfolioId, r.Draft, r.DisciplineIds ?? Array.Empty<Guid>()), ct);
            return ApiResults.Created(result, made => $"/api/v1/work/{made.WorkItemId}");
        })
            .WithName("ConfirmWorkFromRepository")
            .Produces<RepositoryImportResultDto>(StatusCodes.Status201Created)
            .WithSummary("Creates the piece from the draft, corrected or not: the item, its code facet, its README block.");

        var item = app.MapGroup("/api/v1/work/{workItemId:guid}").WithTags("Work").WithFolioProblems();

        item.MapGet("/", (Guid workItemId, ICurrentUser user,
                IQueryHandler<GetWorkItemByIdQuery, WorkItemDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetWorkItemByIdQuery(actor, workItemId), ct)))
            .WithName("GetWorkItem")
            .Produces<WorkItemDto>(StatusCodes.Status200OK)
            .EmitsVersion(EntityKind.WorkItem, "workItemId");

        item.MapPut("/", (Guid workItemId, UpdateWorkBasicsRequest r, ICurrentUser user,
                ICommandHandler<UpdateWorkItemBasicsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateWorkItemBasicsCommand(actor, workItemId, r.Title, r.Summary, r.Start, r.End), ct)))
            .WithName("UpdateWorkItemBasics")
            .Produces(StatusCodes.Status204NoContent)
            // The one edit two admin tabs genuinely collide on: the title and summary of a case
            // study somebody is in the middle of writing.
            .RequiresIfMatch(EntityKind.WorkItem, "workItemId");

        item.MapPut("/slug", (Guid workItemId, ChangeSlugRequest r, ICurrentUser user,
                ICommandHandler<ChangeWorkItemSlugCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ChangeWorkItemSlugCommand(actor, workItemId, r.Slug), ct)))
            .WithName("ChangeWorkItemSlug")
            .Produces(StatusCodes.Status204NoContent);

        item.MapPut("/seo", (Guid workItemId, SeoRequest r, ICurrentUser user,
                ICommandHandler<UpdateWorkItemSeoCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UpdateWorkItemSeoCommand(actor, workItemId, r.MetaTitle, r.MetaDescription, r.OgImageId), ct)))
            .WithName("UpdateWorkItemSeo")
            .Produces(StatusCodes.Status204NoContent);

        item.MapPut("/cover", (Guid workItemId, SetCoverRequest r, ICurrentUser user,
                ICommandHandler<SetWorkItemCoverCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetWorkItemCoverCommand(actor, workItemId, r.MediaId), ct)))
            .WithName("SetWorkItemCover")
            .Produces(StatusCodes.Status204NoContent);

        item.MapPut("/blocks", (Guid workItemId, ReplaceBlocksRequest r, ICurrentUser user,
                ICommandHandler<ReplaceWorkItemBlocksCommand, int> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new ReplaceWorkItemBlocksCommand(actor, workItemId, r.Blocks ?? Array.Empty<BlockDto>()), ct)))
            .WithName("ReplaceWorkItemBlocks")
            .Produces<int>(StatusCodes.Status200OK)
            .WithSummary("Order comes from array position, so reordering is just a re-send.");

        item.MapPost("/blocks", (Guid workItemId, AppendBlockRequest r, ICurrentUser user,
                ICommandHandler<AppendWorkItemBlockCommand, int> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new AppendWorkItemBlockCommand(actor, workItemId, r.Block), ct)))
            .WithName("AppendWorkItemBlock")
            .Produces<int>(StatusCodes.Status200OK)
            .WithSummary("Appends one block; returns the new block count.");

        item.MapDelete("/blocks/{blockId:guid}", (Guid workItemId, Guid blockId, ICurrentUser user,
                ICommandHandler<RemoveWorkItemBlockCommand, int> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new RemoveWorkItemBlockCommand(actor, workItemId, blockId), ct)))
            .WithName("RemoveWorkItemBlock")
            .Produces<int>(StatusCodes.Status200OK)
            .WithSummary("Removes one block and closes the gap; returns the new block count.");

        item.MapPut("/layout", (Guid workItemId, SetLayoutRequest r, ICurrentUser user,
                ICommandHandler<SetWorkItemLayoutCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetWorkItemLayoutCommand(actor, workItemId, r.Layout), ct)))
            .WithName("SetWorkItemLayout")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("null clears the override and the preset takes over.");

        item.MapPut("/tags", (Guid workItemId, TagsRequest r, ICurrentUser user,
                ICommandHandler<ReplaceWorkItemTagsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplaceWorkItemTagsCommand(actor, workItemId, r.TagIds ?? Array.Empty<Guid>()), ct)))
            .WithName("ReplaceWorkItemTags")
            .Produces(StatusCodes.Status204NoContent);

        // One route for every facet, because the facet names itself. Three kind-shaped routes
        // would have become seven, and an eighth facet an eighth route.
        item.MapPut("/facets", (Guid workItemId, FacetDto r, ICurrentUser user,
                ICommandHandler<SetWorkItemFacetCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetWorkItemFacetCommand(actor, workItemId, r), ct)))
            .WithName("SetWorkItemFacet")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Adds or replaces one facet; the payload names which.");

        item.MapDelete("/facets/{kind}", (Guid workItemId, string kind, ICurrentUser user,
                ICommandHandler<RemoveWorkItemFacetCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RemoveWorkItemFacetCommand(actor, workItemId, kind), ct)))
            .WithName("RemoveWorkItemFacet")
            .Produces(StatusCodes.Status204NoContent);

        // SPEC 19. Per item and optional: a page with no translation falls back to the English
        // it was written in, so adding one is never a prerequisite for publishing.
        item.MapPut("/translations/{language}", (Guid workItemId, string language,
                TranslationRequest r, ICurrentUser user,
                ICommandHandler<SetTranslationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SetTranslationCommand(actor, workItemId, language, r.Title, r.Summary), ct)))
            .WithName("SetWorkItemTranslation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Upsert: translating again replaces the previous version rather than adding one.");

        item.MapGet("/translations", (Guid workItemId, ICurrentUser user,
                IQueryHandler<ListWorkTranslationsQuery, IReadOnlyList<WorkTranslationDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListWorkTranslationsQuery(actor, workItemId), ct)))
            .WithName("ListWorkItemTranslations")
            .Produces<IReadOnlyList<WorkTranslationDto>>(StatusCodes.Status200OK)
            .WithSummary("The translations the piece has, drafts' included - what the public read would fall back past.");

        item.MapDelete("/translations/{language}", (Guid workItemId, string language, ICurrentUser user,
                ICommandHandler<RemoveTranslationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RemoveTranslationCommand(actor, workItemId, language), ct)))
            .WithName("RemoveWorkItemTranslation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Removes the language: its title and summary, and its translated blocks with them.");

        // The case study itself in another language, the way a page is translated: the whole
        // block list for one language, replaced on every save. Needs the title and summary in
        // that language first; a reader of the language gets these blocks under that title.
        item.MapPut("/translations/{language}/blocks", (Guid workItemId, string language,
                ReplaceBlocksRequest r, ICurrentUser user,
                ICommandHandler<SetWorkItemBlockTranslationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetWorkItemBlockTranslationCommand(
                actor, workItemId, language, r.Blocks ?? Array.Empty<BlockDto>()), ct)))
            .WithName("SetWorkItemBlockTranslation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Body as PUT /blocks. Upsert per language; the public read serves them for ?lang=.");

        item.MapDelete("/translations/{language}/blocks", (Guid workItemId, string language, ICurrentUser user,
                ICommandHandler<RemoveWorkItemBlockTranslationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new RemoveWorkItemBlockTranslationCommand(actor, workItemId, language), ct)))
            .WithName("RemoveWorkItemBlockTranslation")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Removes only the translated blocks; the language's title and summary stay.");

        // A new draft started from this piece. Everything that is the piece's content comes along;
        // its SEO, awards, translations, schedule and history do not.
        item.MapPost("/duplicate", async (Guid workItemId, ICurrentUser user,
            ICommandHandler<DuplicateWorkItemCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Created(await h.Handle(new DuplicateWorkItemCommand(actor, workItemId), ct),
                id => $"/api/v1/work/{id}");
        })
            .WithName("DuplicateWorkItem")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("A draft copy: blocks, facets, tags, practices, layout and cover, at \"{slug}-copy\".");

        item.MapPut("/awards", (Guid workItemId, AwardsRequest r, ICurrentUser user,
                ICommandHandler<ReplaceWorkItemAwardsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new ReplaceWorkItemAwardsCommand(actor, workItemId, r.Awards ?? Array.Empty<AwardDto>()), ct)))
            .WithName("ReplaceWorkItemAwards")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("What this work won. Stored newest first, whatever order they arrive in.");

        item.MapPut("/disciplines", (Guid workItemId, SetDisciplinesRequest r, ICurrentUser user,
                ICommandHandler<SetWorkItemDisciplinesCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SetWorkItemDisciplinesCommand(actor, workItemId, r.DisciplineIds ?? Array.Empty<Guid>()), ct)))
            .WithName("SetWorkItemDisciplines")
            .Produces(StatusCodes.Status204NoContent);

        item.MapPost("/publish", (Guid workItemId, ICurrentUser user,
                ICommandHandler<PublishWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new PublishWorkItemCommand(actor, workItemId), ct)))
            .WithName("PublishWorkItem")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Needs a cover image and at least one content block.");

        // A look at a draft from outside the editor: a day-long link to this one piece, drafts
        // included, that the share-link list does not show. The public share routes open it.
        item.MapPost("/preview", (Guid workItemId, ICurrentUser user,
                ICommandHandler<CreateDraftPreviewCommand, DraftPreviewDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new CreateDraftPreviewCommand(actor, workItemId), ct)))
            .WithName("CreateDraftPreview")
            .Produces<DraftPreviewDto>(StatusCodes.Status200OK)
            .WithSummary("{token, url, expiresAt}: 24 hours, this piece only, drafts included; not listed "
                         + "among the share links and not counted against the CV cap.");

        // BUILD-PLAN L3. Finished on a Thursday evening, live on Monday morning, without anybody
        // having to be at a keyboard at the right moment.
        item.MapPut("/schedule", (Guid workItemId, ScheduleRequest r, ICurrentUser user,
                ICommandHandler<SchedulePublicationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SchedulePublicationCommand(actor, workItemId, r.At), ct)))
            .WithName("SchedulePublication")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("A time in the future. The invariants are still checked when it comes due, "
                         + "so an incomplete item is refused then rather than published incomplete.");

        item.MapDelete("/schedule", (Guid workItemId, ICurrentUser user,
                ICommandHandler<CancelScheduledPublicationCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new CancelScheduledPublicationCommand(actor, workItemId), ct)))
            .WithName("CancelScheduledPublication")
            .Produces(StatusCodes.Status204NoContent);

        // docs/ROLES.md. A draft handed over to the owner - by someone who helps, who cannot
        // publish - and taken back: the owner sends it back, or the mark is lifted.
        item.MapPost("/ready", (Guid workItemId, ICurrentUser user,
                ICommandHandler<MarkWorkItemReadyCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new MarkWorkItemReadyCommand(actor, workItemId), ct)))
            .WithName("MarkWorkItemReady")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("\"Ready for the owner\": a draft handed over. Its owner, or someone who helps on its portfolio; "
                         + "drafts only (work.ready_not_draft). Publishing clears it.");

        item.MapDelete("/ready", (Guid workItemId, ICurrentUser user,
                ICommandHandler<ClearWorkItemReadyCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ClearWorkItemReadyCommand(actor, workItemId), ct)))
            .WithName("ClearWorkItemReady")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The hand-over taken back: sent back by the owner, or lifted by whoever marked it.");

        item.MapPost("/unpublish", (Guid workItemId, ICurrentUser user,
                ICommandHandler<UnpublishWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new UnpublishWorkItemCommand(actor, workItemId), ct)))
            .WithName("UnpublishWorkItem")
            .Produces(StatusCodes.Status204NoContent);

        item.MapPost("/archive", (Guid workItemId, ICurrentUser user,
                ICommandHandler<ArchiveWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ArchiveWorkItemCommand(actor, workItemId), ct)))
            .WithName("ArchiveWorkItem")
            .Produces(StatusCodes.Status204NoContent);

        item.MapDelete("/", (Guid workItemId, ICurrentUser user,
                ICommandHandler<DeleteWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteWorkItemCommand(actor, workItemId), ct)))
            .WithName("DeleteWorkItem")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The first call bins it: hidden everywhere, restorable, references kept. "
                         + "The second destroys it and releases them.");

        item.MapPost("/restore", (Guid workItemId, ICurrentUser user,
                ICommandHandler<RestoreWorkItemCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RestoreWorkItemCommand(actor, workItemId), ct)))
            .WithName("RestoreWorkItem")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Out of the bin, in whatever publication state it went in. Its showcase "
                         + "place is not restored - that is the owner's arrangement to make again.");

        return app;
    }
}
