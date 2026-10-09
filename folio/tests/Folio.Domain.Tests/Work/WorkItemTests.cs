using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class WorkItemTests
{
    public static void Run()
    {
        Check.Section("Work items");

        var clock = new FixedClock();
        var pid = PortfolioId.New();
        var slug = Slug.Create("subtitle-translator").Value;
        var period = DateRange.Create(new DateOnly(2025, 4, 1), null).Value;

        var discipline = DisciplineId.New();

        Check.Fails(WorkItem.Create(pid, "  ", "A Chrome extension.", slug, period, new[] { discipline }),
            "work.title", "blank title rejected");

        // Filing is not optional. An item under no discipline appears in no list, and something
        // created homeless tends to stay homeless.
        Check.Fails(
            WorkItem.Create(pid, "Subtitle Translator", "Chrome MV3 extension.", slug, period,
                Array.Empty<DisciplineId>()),
            "work.disciplines_required", "work filed under no discipline rejected");
        Check.Fails(
            WorkItem.Create(pid, "Subtitle Translator", "Chrome MV3 extension.", slug, period,
                new[] { discipline, discipline }),
            "work.disciplines_duplicate", "duplicate disciplines rejected");

        var project = WorkItem.Create(pid, "Subtitle Translator", "Chrome MV3 extension.", slug, period,
            new[] { discipline }).Value;

        Check.Fails(project.Publish(clock), "work.cover_required", "publish without cover rejected");
        project.SetCover(MediaId.New());
        Check.Fails(project.Publish(clock), "work.blocks_required", "publish without blocks rejected");

        var body = Markdown.Create("## The problem\nGeorgian subtitles are rare.").Value;
        var block0 = RichTextBlock.Create(0, body).Value;
        Check.Fails(project.AddBlock(RichTextBlock.Create(3, body).Value),
            "work.block_order", "out-of-order block append rejected");
        Check.Ok(project.AddBlock(block0), "first block appended at order 0");

        // The invariant that arrived with facets. Under the old hierarchy an item was always a
        // project or a production or a design, so it always carried something discipline-specific;
        // a facetless item carries nothing a visitor filtering by discipline could be shown.
        Check.Fails(project.Publish(clock), "work.facet_required", "publish without a facet rejected");
        project.SetFacet(CodeFacet.Create(new[] { TechnologyId.New() }).Value);

        // BUILD-PLAN L3, before the item is published: a schedule is a request, not a state.
        Check.Fails(project.SchedulePublish(clock.UtcNow.AddHours(-1), clock), "work.schedule_past",
            "scheduling something for the past is refused - that is what the publish button is for");
        Check.Ok(project.SchedulePublish(clock.UtcNow.AddDays(3), clock), "and for the future is accepted");
        Check.True(project.State == PublicationState.Draft,
            "which leaves it a draft: nothing is public until something publishes it");

        // docs/ROLES.md: a draft handed over to the owner, and the hand-over answered by publishing.
        var helper = UserId.New();
        Check.Ok(project.MarkReady(helper, clock), "a draft is handed over as ready");
        Check.True(project.ReadyBy == helper && project.ReadyAt == clock.UtcNow, "saying who, and when");
        Check.Ok(project.Publish(clock), "publish succeeds with cover, block and facet");
        Check.True(project.ReadyAt is null && project.ReadyBy is null, "and publishing answers the hand-over");
        Check.Fails(project.MarkReady(helper, clock), "work.ready_not_draft", "a published piece is not handed over");
        Check.True(project.ScheduledPublishAt is null,
            "and publishing clears the schedule, so it cannot fire a second time");

        Check.Fails(project.SchedulePublish(clock.UtcNow.AddDays(1), clock), "work.already_published",
            "scheduling something already published would do nothing, and says so");
        Check.True(project.DomainEvents.Any(e => e is WorkItemPublished), "publish raised WorkItemPublished");
        Check.Fails(project.Publish(clock), "work.already_published", "double publish rejected");

        var newSlug = Slug.Create("subtitle-translator-v2").Value;
        Check.Ok(project.ChangeSlug(newSlug, clock), "slug change succeeds");
        Check.True(
            project.DomainEvents.OfType<WorkItemSlugChanged>().Any(e => e.OldSlug == "subtitle-translator"),
            "slug change on published item raised event with old slug");

        // Withdrawal announces itself too, and this is the half that did not. Publishing may
        // reach a cache late without harm; unpublishing may not - until the event existed, a
        // withdrawn item went on being served by every cached surface for as long as the entry
        // lived. Asserted on the event rather than on the state because the state was always
        // right: it was the telling that was missing.
        Check.Ok(project.Unpublish(clock), "a published item unpublishes");
        Check.True(project.DomainEvents.Any(e => e is WorkItemUnpublished),
            "unpublish raised WorkItemUnpublished, so caches are told to drop it");
        Check.Fails(project.Unpublish(clock), "work.not_published", "double unpublish rejected");

        Check.Ok(project.Publish(clock), "and it can be published again");
        Check.Ok(project.Archive(clock), "a published item archives");
        Check.True(project.DomainEvents.Any(e => e is WorkItemArchived),
            "archiving raised WorkItemArchived, which is a different event from unpublishing");

        var b1 = RichTextBlock.Create(0, body).Value;
        var b2 = RichTextBlock.Create(2, body).Value;
        Check.Fails(project.ReplaceBlocks(new ContentBlock[] { b1, b2 }),
            "work.blocks_invalid", "non-contiguous block orders rejected");

        // What the three deleted subtypes used to assert, asked of the facets that replaced them.
        // The rules did not move to a weaker place; they moved to the factories that own them.
        Check.Fails(
            FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.FullProduction,
                video: MediaId.New(), duration: TimeSpan.Zero),
            "facet.duration", "zero-duration film rejected");

        var gallery = MediaId.New();
        Check.Fails(
            GalleryFacet.Create(new[]
            {
                GalleryItem.Create(0, gallery).Value,
                GalleryItem.Create(1, gallery).Value
            }),
            "facet.items_duplicate", "duplicate gallery entries rejected");

        var tech = TechnologyId.New();
        Check.Fails(CodeFacet.Create(new[] { tech, tech }),
            "facet.tech_duplicate", "duplicate tech stack rejected");

        var design = DesignFacet.Create(DisciplineId.New(), client: new ClientRef("Chris Berkenkamp")).Value;
        Check.True(design.Client is { Name: "Chris Berkenkamp" }, "design facet carries client");
    }
}
