using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// The work item's remaining stable error codes, each provoked once (BUILD-PLAN C45): the
/// block factories, the film credits, the game jam note, and the bin.
/// </summary>
public static class WorkErrorTests
{
    public static void Run()
    {
        Check.Section("Work / Error codes");

        var body = Markdown.Create("## A heading\nSome prose about the work.").Value;
        Check.Fails(RichTextBlock.Create(-1, body), "block.order", "negative block order rejected");
        Check.Fails(MediaBlock.Create(0, MediaId.New(), MediaLayout.Wide, caption: new string('c', 301)),
            "block.caption_long", "301-character caption rejected");
        Check.Fails(CodeBlock.Create(0, "  ", "var x = 1;"), "block.language", "blank code language rejected");
        Check.Fails(CodeBlock.Create(0, "csharp", "  "), "block.code", "blank code rejected");
        Check.Fails(DiagramBlock.Create(0, "  ", interactive: false), "block.diagram_source", "blank diagram source rejected");
        Check.Fails(DiagramBlock.Create(0, "graph TD; A-->B", interactive: true, steps: new[] { "First", " " }),
            "block.steps_empty", "blank diagram step rejected");
        Check.Fails(MetricsBlock.Create(0, new[] { new Metric("Latency", " ", "ms") }),
            "block.metrics_fields", "metric without a value rejected");
        Check.Fails(SeoMetadata.Create(null, new string('d', 161)), "seo.description_long", "161-character meta description rejected");

        Check.Fails(Credit.Create(CreditRole.Music, "  "), "credit.name", "blank credit name rejected");
        Check.Fails(Credit.Create(CreditRole.Music, "Nino", attribution: new string('a', Credit.MaxAttribution + 1)),
            "credit.attribution", "over-long attribution rejected");
        var credits = Enumerable.Range(0, FilmFacet.MaxCredits + 1)
            .Select(i => Credit.Create(CreditRole.Other, $"Person {i}").Value).ToList();
        Check.Fails(FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director, credits: credits),
            "facet.credits", "31 credits rejected");
        var music = Credit.Create(CreditRole.Music, "Nino").Value;
        Check.Fails(FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director, credits: new[] { music, music }),
            "facet.credits_duplicate", "the same person in the same role twice rejected");

        Check.Fails(GameFacet.Create("Unity", new[] { Platform.Web }, ReleaseStatus.GameJam,
                jamName: "Ludum Dare 55", jamPlacement: new string('p', GameFacet.MaxShortNote + 1)),
            "facet.jam_placement", "over-long jam placement rejected");

        var clock = new FixedClock();
        var pid = PortfolioId.New();
        var slug = Slug.Create("subtitle-translator").Value;
        var period = DateRange.Create(new DateOnly(2025, 4, 1), null).Value;
        Check.Fails(WorkItem.Create(pid, "Subtitle Translator", "  ", slug, period, new[] { DisciplineId.New() }),
            "work.summary", "blank summary rejected");

        var item = Some.WorkItem().Build();
        var tag = TagId.New();
        Check.Fails(item.ReplaceTags(new[] { tag, tag }), "work.tags_duplicate", "the same tag twice rejected");

        Check.Fails(item.Restore(), "work.not_deleted", "restoring an item that is not binned rejected");
        Check.Ok(item.Bin(clock), "a live item goes to the bin");
        Check.Fails(item.Bin(clock), "work.already_deleted", "binning it again rejected");

        var archived = Some.WorkItem().Published(clock).Build();
        Check.Ok(archived.Archive(clock), "a published item archives");
        Check.Fails(archived.SchedulePublish(clock.UtcNow.AddDays(1), clock),
            "work.archived", "an archived item cannot schedule a publication");
    }
}
