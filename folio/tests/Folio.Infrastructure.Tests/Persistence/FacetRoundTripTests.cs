using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Json;
using Folio.TestKit;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// Every field of every facet survives being written and read back.
///
/// <para>A plain round trip cannot prove this. Seven facets carry roughly a hundred fields
/// between them, and a field forgotten in <c>FacetMap.From</c> AND in <c>FacetMap.To</c> round
/// trips perfectly: it leaves as nothing and comes back as nothing. The test would agree with
/// itself while the data quietly disappeared.</para>
///
/// <para>So the check is made in two halves that fail independently. First, every property that
/// holds a value must appear by name in the written JSON — that catches the field dropped on the
/// way out. Second, the facet is read back, written again, and the two payloads must match — that
/// catches the field dropped on the way in, because the second payload would be missing it.</para>
///
/// <para>Each facet below is populated to the last optional field on purpose. A null would be
/// omitted from the payload by <c>WhenWritingNull</c> and would let the first half pass for the
/// wrong reason.</para>
/// </summary>
public static class FacetRoundTripTests
{
    public static void Run()
    {
        Check.Section("Facets / every field survives storage");

        foreach (var facet in Populated())
            Verify(facet);

        Check.True(Populated().Select(f => f.Kind).Distinct().Count() == 8,
            "all eight facet kinds are covered by this test");

        // The eighth kind exists in the enum, so a facet added later without a FacetMap arm
        // fails here rather than at three in the morning on a save.
        Check.True(Enum.GetValues<FacetKind>().Length == 8,
            "no facet kind exists that this test does not populate");
    }

    private static void Verify(WorkFacet facet)
    {
        var name = facet.Kind.ToString().ToLowerInvariant();
        var json = JsonStore.Write(FacetMap.From(facet));

        // Half one: nothing was dropped on the way out.
        var missing = facet.GetType()
            .GetProperties()
            .Where(p => p.Name != nameof(WorkFacet.Kind))
            .Where(p => p.GetValue(facet) is not null)
            .Select(p => p.Name)
            .Where(p => !json.Contains($"\"{p}\":", StringComparison.Ordinal))
            .ToList();

        Check.True(missing.Count == 0,
            missing.Count == 0
                ? $"{name}: every populated field reaches the stored payload"
                : $"{name}: these fields never reach storage - {string.Join(", ", missing)}");

        // Half two: nothing was dropped on the way in.
        var back = FacetMap.To(JsonStore.Read<FacetSnap>(json));
        Check.True(JsonStore.Write(FacetMap.From(back)) == json,
            $"{name}: reading a stored facet back produces the same facet");

        Check.True(back.Kind == facet.Kind, $"{name}: the discriminator survives");
    }

    private static IReadOnlyList<WorkFacet> Populated()
    {
        var url = WebUrl.Create("https://example.com/a").Value;
        var media = MediaId.New();
        var aspect = AspectRatio.Create(16, 9).Value;

        return new WorkFacet[]
        {
            CodeFacet.Create(
                new[] { TechnologyId.New() },
                repository: url, live: url, package: url,
                myRole: "Backend", teamSize: 2,
                stats: new RepoStats(12, 2, "C#", new DateOnly(2026, 8, 30), 600, 120)).Value,

            GameFacet.Create("Unity", new[] { Platform.Windows }, ReleaseStatus.GameJam,
                engineVersion: "6000.0 LTS", renderPipeline: "URP",
                inputs: new[] { InputMethod.Gamepad }, genre: "Twin-stick",
                playableUrl: url, stores: new[] { new StorePage(Storefront.Itch, url) },
                teamSize: 3, myRole: "Gameplay programmer",
                jamName: "Ludum Dare 57", jamPlacement: "12 / 480",
                buildSizeMb: 40, playtime: "~20 min",
                systems: new[]
                {
                    SystemNote.Create(0, "Ability system", "Cooldowns leaked", "A registry",
                        "csharp", "class Ability { }", url, media).Value
                },
                trailer: media).Value,

            FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director,
                video: media, poster: media, duration: TimeSpan.FromMinutes(3),
                client: new ClientRef("Chris Berkenkamp"),
                tools: new[] { ToolId.New() }, aspect: aspect,
                spokenLanguage: "ka-GE", subtitles: new[] { "en", "ka" },
                externalUrl: url,
                credits: new[]
                {
                    Credit.Create(CreditRole.Music, "Epidemic Sound",
                        "Music: \"Slow Return\" by Ourside, licensed via Epidemic Sound", url).Value
                }).Value,

            SequenceFacet.Create(
                Enumerable.Range(0, 3)
                    .Select(i => Panel.Create(i, media, $"{i + 1}A",
                        "INT. WORKSHOP - NIGHT", "She turns.", "\"Not yet.\"", "slow push in",
                        35, 2400, Transition.MatchCut, media).Value)
                    .ToList(),
                aspect, frameRate: 24, boardNote: "Cut on the turn.").Value,

            GalleryFacet.Create(
                new[] { GalleryItem.Create(0, media, "Final frame").Value },
                LayoutPrimitive.Masonry).Value,

            BoardsFacet.Create(new[]
            {
                Board.Create(Guid.NewGuid(), "Characters", 0,
                    new[] { BoardItem.Create(0, media, "The keeper, front").Value }).Value,
                Board.Create(Guid.NewGuid(), "Style frames", 1, Array.Empty<BoardItem>(), isPublic: false).Value
            }).Value,

            DesignFacet.Create(DisciplineId.New(),
                client: new ClientRef("Chris Berkenkamp"),
                tools: new[] { ToolId.New() },
                deliverables: new[] { "Logo suite", "Brand guidelines" }).Value,

            ProvenanceFacet.Create(
                new[]
                {
                    GenerationStep.Create(0, StepKind.Still, "Kling", "2.1",
                        "a workshop at night", "no text", 42L,
                        new[] { media }, media, 3, false, "Third pass held.").Value
                },
                summary: "Stills generated, graded, cut.").Value,
        };
    }
}
