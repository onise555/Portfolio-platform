using Folio.Domain.Common;
using Folio.Domain.Work;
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

        Check.Fails(SoftwareProject.Create(pid, "  ", "A Chrome extension.", slug, period),
            "work.title", "blank title rejected");

        var tech = TechnologyId.New();
        Check.Fails(
            SoftwareProject.Create(pid, "Subtitle Translator", "Chrome MV3 extension.", slug, period,
                new[] { tech, tech }),
            "work.tech_duplicate", "duplicate tech stack rejected");

        var project = SoftwareProject.Create(pid, "Subtitle Translator", "Chrome MV3 extension.", slug, period).Value;

        Check.Fails(project.Publish(clock), "work.cover_required", "publish without cover rejected");
        project.SetCover(MediaId.New());
        Check.Fails(project.Publish(clock), "work.blocks_required", "publish without blocks rejected");

        var body = Markdown.Create("## The problem\nGeorgian subtitles are rare.").Value;
        var block0 = RichTextBlock.Create(0, body).Value;
        Check.Fails(project.AddBlock(RichTextBlock.Create(3, body).Value),
            "work.block_order", "out-of-order block append rejected");
        Check.Ok(project.AddBlock(block0), "first block appended at order 0");

        Check.Ok(project.Publish(clock), "publish succeeds with cover + block");
        Check.True(project.DomainEvents.Any(e => e is WorkItemPublished), "publish raised WorkItemPublished");
        Check.Fails(project.Publish(clock), "work.already_published", "double publish rejected");

        var newSlug = Slug.Create("subtitle-translator-v2").Value;
        Check.Ok(project.ChangeSlug(newSlug, clock), "slug change succeeds");
        Check.True(
            project.DomainEvents.OfType<WorkItemSlugChanged>().Any(e => e.OldSlug == "subtitle-translator"),
            "slug change on published item raised event with old slug");

        var b1 = RichTextBlock.Create(0, body).Value;
        var b2 = RichTextBlock.Create(2, body).Value;
        Check.Fails(project.ReplaceBlocks(new ContentBlock[] { b1, b2 }),
            "work.blocks_invalid", "non-contiguous block orders rejected");

        Check.Fails(
            MediaProduction.Create(pid, "CEO Ep4", "Vertical AI drama.", Slug.Create("ceo-ep4").Value, period,
                MediaId.New(), TimeSpan.Zero, ProductionRole.FullProduction),
            "work.duration", "zero-duration media rejected");

        var gallery = MediaId.New();
        Check.Fails(
            DesignWork.Create(pid, "Brand kit", "Logo and palette.", Slug.Create("brand-kit").Value, period,
                DesignDiscipline.Graphic, new[] { gallery, gallery }),
            "work.gallery_duplicate", "duplicate gallery entries rejected");

        var design = DesignWork.Create(pid, "CEO key art", "Poster set for the series.",
            Slug.Create("ceo-key-art").Value, period, DesignDiscipline.Graphic,
            client: new ClientRef("Chris Berkenkamp")).Value;
        Check.True(design.Client is { Name: "Chris Berkenkamp" }, "design work carries client");
    }
}
