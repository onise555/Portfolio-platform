using Folio.Application.Contracts;
using Folio.Application.Portfolios;
using Folio.Application.Work;
using Folio.Domain.Common;
using Folio.TestKit;

namespace Folio.Application.Tests;

public static class WorkUseCaseTests
{
    public static async Task<(Guid Project, Guid Design)> Run(TestWorld w, Guid owner, Guid portfolioId)
    {
        Check.Section("Work items");

        var software = new CreateSoftwareProjectHandler(w.Portfolios, w.Work, w.Uow);
        var cmd = new CreateSoftwareProjectCommand(owner, portfolioId, "Subtitle Translator",
            "Chrome MV3 extension with a shared translation memory.", "subtitle-translator",
            new DateOnly(2025, 4, 1), null, "https://github.com/onise/subtitle-translator", null,
            Array.Empty<Guid>());
        var project = await software.Handle(cmd, default);
        Check.Ok(project, "software project created");
        Check.Fails(await software.Handle(cmd, default), "work.slug_taken", "duplicate slug rejected");

        var media = new CreateMediaProductionHandler(w.Portfolios, w.Work, w.Uow);
        var episode = await media.Handle(new CreateMediaProductionCommand(owner, portfolioId, "CEO Ep4",
            "Vertical AI drama episode.", "ceo-ep4", new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 1),
            Guid.NewGuid(), 180, "FullProduction", "Chris Berkenkamp", Array.Empty<Guid>()), default);
        Check.Ok(episode, "media production created");
        Check.Fails(await media.Handle(new CreateMediaProductionCommand(owner, portfolioId, "Bad", "Bad.",
            "bad-duration", new DateOnly(2026, 3, 1), null, Guid.NewGuid(), 0, "FullProduction", null,
            Array.Empty<Guid>()), default), "work.duration", "zero duration rejected");

        var design = new CreateDesignWorkHandler(w.Portfolios, w.Work, w.Uow);
        var art = await design.Handle(new CreateDesignWorkCommand(owner, portfolioId, "CEO key art",
            "Poster set.", "ceo-key-art", new DateOnly(2026, 2, 1), null, "Graphic",
            Array.Empty<Guid>(), "Chris Berkenkamp", Array.Empty<Guid>()), default);
        Check.Ok(art, "design work created");

        Check.Section("Work editing");

        var basics = new UpdateWorkItemBasicsHandler(w.Work, w.Portfolios, w.Uow);
        Check.Ok(await basics.Handle(new UpdateWorkItemBasicsCommand(owner, project.Value,
            "Subtitle Translator", "Real-time Georgian subtitles in the browser.",
            new DateOnly(2025, 4, 1), null), default), "basics updated");

        var kindUpdate = new UpdateMediaProductionHandler(w.Work, w.Portfolios, w.Uow);
        Check.Fails(await kindUpdate.Handle(new UpdateMediaProductionCommand(owner, project.Value,
                Guid.NewGuid(), 120, "Editor", null, Array.Empty<Guid>()), default),
            "work.wrong_kind", "media update refused on a software project");
        Check.Ok(await kindUpdate.Handle(new UpdateMediaProductionCommand(owner, episode.Value,
                Guid.NewGuid(), 240, "Director", "Chris Berkenkamp", Array.Empty<Guid>()), default),
            "media production updated");

        var blocks = new ReplaceWorkItemBlocksHandler(w.Work, w.Portfolios, w.Uow);
        Check.Fails(await blocks.Handle(new ReplaceWorkItemBlocksCommand(owner, project.Value,
            new[] { new BlockDto("hologram") }), default), "block.unknown_type", "unknown block type rejected");
        var count = await blocks.Handle(new ReplaceWorkItemBlocksCommand(owner, project.Value, new[]
        {
            new BlockDto("richText", Markdown: "## Problem\nGeorgian subtitles are rare."),
            new BlockDto("metrics", Metrics: new[] { new MetricDto("Tests", "392", null) })
        }), default);
        Check.True(count.Value == 2, "blocks stored with server-assigned order");

        var publish = new PublishWorkItemHandler(w.Work, w.Portfolios, w.Uow, w.Clock);
        Check.Fails(await publish.Handle(new PublishWorkItemCommand(owner, project.Value), default),
            "work.cover_required", "domain invariant surfaces through the handler");
        var cover = new SetWorkItemCoverHandler(w.Work, w.Portfolios, w.Uow);
        await cover.Handle(new SetWorkItemCoverCommand(owner, project.Value, Guid.NewGuid()), default);
        Check.Ok(await publish.Handle(new PublishWorkItemCommand(owner, project.Value), default),
            "work item published");

        Check.Section("Work queries");

        var listAll = new ListWorkItemsHandler(w.Portfolios, w.Work);
        var all = await listAll.Handle(new ListWorkItemsQuery(owner, portfolioId, "All", null, null), default);
        Check.True(all.Value.TotalCount == 3 && all.Value.Items.Count == 3, "owner sees drafts and published alike");
        var onlySoftware = await listAll.Handle(new ListWorkItemsQuery(owner, portfolioId, "Software", null, null), default);
        Check.True(onlySoftware.Value.TotalCount == 1, "kind filter applied");

        var listPublic = new ListPublishedWorkHandler(w.Portfolios, w.Work);
        var published = await listPublic.Handle(new ListPublishedWorkQuery("onise-dev", "All", null, null), default);
        Check.True(published.Value.TotalCount == 1, "visitors see published work only");

        var detail = new GetWorkItemByIdHandler(w.Work, w.Portfolios);
        var dto = await detail.Handle(new GetWorkItemByIdQuery(owner, episode.Value), default);
        Check.True(dto.Value.Kind == "Media" && dto.Value.Client == "Chris Berkenkamp",
            "the projection carries kind-specific fields");

        Check.Section("Showcase, sharing, feedback, deletion");

        var showcase = new SetPortfolioShowcaseHandler(w.Portfolios, w.Uow);
        Check.Ok(await showcase.Handle(new SetPortfolioShowcaseCommand(owner, portfolioId,
            new[] { project.Value, art.Value }), default), "showcase set");

        return (project.Value, art.Value);
    }
}
