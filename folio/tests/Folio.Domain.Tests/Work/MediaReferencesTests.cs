using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// The aggregate knows where it keeps its pictures.
///
/// <para>Every public response referred to media by id, and the only route that resolved an id
/// was the owner's - so a visitor could draw a case study's cover and nothing else. The fix
/// resolves <c>MediaReferences()</c> once per response, which makes this method the one place a
/// forgotten picture would go missing. So it is proved by assembly: an item carrying one of
/// every media-bearing thing, and the set it reports counted against what was put in.</para>
/// </summary>
public static class MediaReferencesTests
{
    public static void Run()
    {
        Check.Section("Work item / it knows every picture it refers to");
        EveryPlaceIsCounted();
    }

    private static void EveryPlaceIsCounted()
    {
        var item = WorkItem.Create(PortfolioId.New(), "Signal Loss", "A game.", Slug.Create("signal-loss").Value,
            DateRange.Create(new DateOnly(2025, 1, 1), null).Value, new[] { DisciplineId.New() }).Value;

        Check.True(item.MediaReferences().Count == 0, "a bare item refers to no media");

        var cover = MediaId.New();
        var og = MediaId.New();
        var blockMedia = MediaId.New();
        var before = MediaId.New();
        var after = MediaId.New();
        var video = MediaId.New();
        var poster = MediaId.New();
        var galleryA = MediaId.New();
        var galleryB = MediaId.New();
        var panelImage = MediaId.New();
        var deliveredShot = MediaId.New();
        var clip = MediaId.New();
        var trailer = MediaId.New();
        var reference = MediaId.New();
        var output = MediaId.New();

        item.SetCover(cover);
        Check.Ok(item.UpdateSeo(SeoMetadata.Create("Signal Loss", "A game about a radio.", og).Value), "og:image set");

        Check.Ok(item.ReplaceBlocks(new ContentBlock[]
        {
            RichTextBlock.Create(0, Markdown.Create("Some words.").Value).Value,
            MediaBlock.Create(1, blockMedia, MediaLayout.Wide).Value,
            ComparisonBlock.Create(2, before, after, ComparisonMode.Slider).Value,
        }), "blocks with a media block and a comparison block");

        var panelB = MediaId.New();
        var panelC = MediaId.New();
        var panels = new[]
        {
            Panel.Create(0, panelImage, "1A", deliveredShot: deliveredShot).Value,
            Panel.Create(1, panelB, "1B").Value,
            Panel.Create(2, panelC, "1C").Value,
        };
        var note = SystemNote.Create(0, "Radio", "Static.", "A filter.", clip: clip).Value;
        var step = GenerationStep.Create(0, StepKind.Still, "Model", references: new[] { reference }, output: output).Value;

        Check.Ok(item.ReplaceFacets(new WorkFacet[]
        {
            FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director,
                video: video, poster: poster, duration: TimeSpan.FromMinutes(3)).Value,
            GalleryFacet.Create(new[]
            {
                GalleryItem.Create(0, galleryA).Value,
                GalleryItem.Create(1, galleryB).Value,
            }).Value,
            SequenceFacet.Create(panels, AspectRatio.Create(16, 9).Value).Value,
            GameFacet.Create("Unity", new[] { Platform.Web }, ReleaseStatus.Prototype, systems: new[] { note }, trailer: trailer).Value,
            ProvenanceFacet.Create(new[] { step }).Value,
        }), "one of every media-bearing facet");

        var expected = new HashSet<MediaId>
        {
            cover, og, blockMedia, before, after, video, poster, galleryA, galleryB,
            panelImage, panelB, panelC, deliveredShot, clip, trailer, reference, output,
        };

        var found = item.MediaReferences();

        Check.True(found.SetEquals(expected),
            found.SetEquals(expected)
                ? $"all {expected.Count} references are reported - cover, og:image, two block kinds, five facets"
                : "missing: " + string.Join(", ", expected.Except(found).Select(m => Name(m)))
                  + "; extra: " + found.Except(expected).Count());

        // The same picture in two places is one asset to resolve, not two.
        item.SetCover(blockMedia);
        Check.True(item.MediaReferences().Count == expected.Count - 1,
            "an asset used twice is reported once");

        string Name(MediaId m) =>
            m == cover ? "cover" : m == og ? "og" : m == blockMedia ? "blockMedia" : m == before ? "before"
            : m == after ? "after" : m == video ? "video" : m == poster ? "poster" : m == galleryA ? "galleryA"
            : m == galleryB ? "galleryB" : m == panelImage ? "panelImage" : m == panelB ? "panelB" : m == panelC ? "panelC"
            : m == deliveredShot ? "deliveredShot"
            : m == clip ? "clip" : m == reference ? "reference" : m == output ? "output" : "?";
    }
}
