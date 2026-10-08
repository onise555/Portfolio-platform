using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class FacetTests
{
    private static readonly Platform[] Web = { Platform.Web };

    public static void Run()
    {
        Check.Section("Facets / game");
        GameFacetRules();

        Check.Section("Facets / system notes");
        SystemNoteRules();

        Check.Section("Facets / code");
        CodeFacetRules();

        Check.Section("Facets / attachment to a work item");
        AttachmentRules();
    }

    private static void GameFacetRules()
    {
        Check.Fails(GameFacet.Create("  ", Web, ReleaseStatus.Prototype),
            "facet.engine", "blank engine rejected");
        Check.Fails(GameFacet.Create(new string('u', 41), Web, ReleaseStatus.Prototype),
            "facet.engine", "over-long engine rejected");
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, engineVersion: new string('6', 21)),
            "facet.engine_version", "over-long engine version rejected");
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, renderPipeline: new string('u', 41)),
            "facet.render_pipeline", "over-long render pipeline rejected");

        Check.Fails(GameFacet.Create("Unity", Array.Empty<Platform>(), ReleaseStatus.Prototype),
            "facet.platforms", "a game with no platform rejected");
        Check.Fails(GameFacet.Create("Unity", new[] { Platform.Web, Platform.Web }, ReleaseStatus.Prototype),
            "facet.platforms_duplicate", "duplicate platforms rejected");
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype,
                inputs: new[] { InputMethod.Gamepad, InputMethod.Gamepad }),
            "facet.inputs_duplicate", "duplicate input methods rejected");
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, genre: new string('g', 41)),
            "facet.genre", "over-long genre rejected");

        // The trailer is a clip in the library, optional, and kept as given: a prototype has
        // none, a shipped game opens on it.
        var trailer = MediaId.New();
        Check.True(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype).Value.Trailer is null,
            "a game without a trailer has none");
        Check.True(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, trailer: trailer).Value.Trailer == trailer,
            "a game keeps its trailer");

        var itch = WebUrl.Create("https://tsots.itch.io/thing").Value;
        var steam = WebUrl.Create("https://store.steampowered.com/app/1").Value;

        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, stores: new[]
            {
                new StorePage(Storefront.Itch, itch),
                new StorePage(Storefront.Itch, steam)
            }),
            "facet.stores_duplicate", "the same storefront twice rejected");

        // The invariant ARCHITECTURE states, which FIELD-REFERENCE narrowed to PlayableUrl alone.
        // A title that shipped on Steam has a store page and no playable URL, and is still shipped.
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Released),
            "facet.release_unreachable", "a released game reachable nowhere rejected");
        Check.Ok(GameFacet.Create("Unity", Web, ReleaseStatus.Released, playableUrl: itch),
            "released with a playable url accepted");
        Check.Ok(GameFacet.Create("Unity", Web, ReleaseStatus.Released,
                stores: new[] { new StorePage(Storefront.Steam, steam) }),
            "released with only a store page accepted");

        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, teamSize: 0),
            "facet.team_size", "a team of zero rejected");
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, teamSize: 501),
            "facet.team_size", "an implausible team size rejected");
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, myRole: new string('r', 121)),
            "facet.role", "over-long role rejected");

        // Scale honesty: past a team of one, an unnamed role reads as solo work.
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, teamSize: 4),
            "facet.role_required", "team work without a stated role rejected");
        Check.Ok(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, teamSize: 4, myRole: "Gameplay programmer"),
            "team work with a stated role accepted");
        Check.Ok(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, teamSize: 1),
            "solo work needs no role");

        Check.Fails(GameFacet.Create("Godot", Web, ReleaseStatus.GameJam),
            "facet.jam_name_required", "a jam entry that does not name the jam rejected");
        Check.Fails(GameFacet.Create("Godot", Web, ReleaseStatus.GameJam, jamName: new string('j', 81)),
            "facet.jam_name", "over-long jam name rejected");
        Check.Ok(GameFacet.Create("Godot", Web, ReleaseStatus.GameJam, jamName: "Ludum Dare 57", jamPlacement: "12 / 480"),
            "a named jam entry accepted");

        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, buildSizeMb: 0),
            "facet.build_size", "a zero-megabyte build rejected");
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, buildSizeMb: 4001),
            "facet.build_size", "an implausible build size rejected");
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, playtime: new string('p', 41)),
            "facet.playtime", "over-long playtime rejected");

        var notes = Enumerable.Range(0, 13)
            .Select(i => SystemNote.Create(i, $"System {i}", "Problem", "Approach").Value)
            .ToList();
        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, systems: notes),
            "facet.systems", "more than twelve system notes rejected");

        Check.Fails(GameFacet.Create("Unity", Web, ReleaseStatus.Prototype, systems: new[]
            {
                SystemNote.Create(0, "Ability system", "Problem", "Approach").Value,
                SystemNote.Create(2, "Save system", "Problem", "Approach").Value
            }),
            "facet.systems_order", "a gap in system note order rejected");

        var facet = GameFacet.Create("Unity", new[] { Platform.Windows, Platform.Web },
            ReleaseStatus.Demo, engineVersion: "6000.0 LTS", renderPipeline: "URP",
            inputs: new[] { InputMethod.KeyboardMouse, InputMethod.Gamepad },
            genre: "Twin-stick", playableUrl: itch, teamSize: 1, playtime: "~20 min",
            systems: new[]
            {
                SystemNote.Create(1, "Save system", "Problem", "Approach").Value,
                SystemNote.Create(0, "Ability system", "Problem", "Approach",
                    "csharp", "public sealed class Ability { }").Value
            });

        Check.Ok(facet, "a fully described game facet accepted");
        Check.True(facet.Value.Kind == FacetKind.Game, "a game facet reports its kind");
        Check.True(facet.Value.Systems[0].Name == "Ability system",
            "system notes are stored in order, not in the order they were passed");
    }

    private static void SystemNoteRules()
    {
        Check.Fails(SystemNote.Create(-1, "Ability system", "Problem", "Approach"),
            "system.order", "a negative system note order rejected");
        Check.Fails(SystemNote.Create(0, " ", "Problem", "Approach"),
            "system.name", "an unnamed system rejected");
        Check.Fails(SystemNote.Create(0, "Ability system", " ", "Approach"),
            "system.problem", "a system note with no problem rejected");
        Check.Fails(SystemNote.Create(0, "Ability system", "Problem", new string('a', 1201)),
            "system.approach", "an over-long approach rejected");

        // A snippet with no language cannot be highlighted; a language with no snippet says nothing.
        Check.Fails(SystemNote.Create(0, "Ability system", "Problem", "Approach", snippet: "var x = 1;"),
            "system.snippet", "a snippet with no language rejected");
        Check.Fails(SystemNote.Create(0, "Ability system", "Problem", "Approach", language: "csharp"),
            "system.snippet", "a language with no snippet rejected");
        Check.Ok(SystemNote.Create(0, "Ability system", "Problem", "Approach", "csharp", "var x = 1;"),
            "a snippet with its language accepted");
    }

    private static void CodeFacetRules()
    {
        var tech = TechnologyId.New();

        Check.Fails(CodeFacet.Create(Array.Empty<TechnologyId>()),
            "facet.tech_stack", "a code facet with no technology rejected");
        Check.Fails(CodeFacet.Create(Enumerable.Range(0, 21).Select(_ => TechnologyId.New()).ToList()),
            "facet.tech_stack", "more than twenty technologies rejected");
        Check.Fails(CodeFacet.Create(new[] { tech, tech }),
            "facet.tech_duplicate", "duplicate technologies rejected");

        Check.Fails(CodeFacet.Create(new[] { tech }, teamSize: 600),
            "facet.team_size", "an implausible team size rejected");
        Check.Fails(CodeFacet.Create(new[] { tech }, teamSize: 3),
            "facet.role_required", "team work without a stated role rejected");

        Check.Fails(CodeFacet.Create(new[] { tech }, stats: new RepoStats(-1, 0, null, null, null, null)),
            "facet.repo_stats", "negative stars rejected");
        Check.Fails(CodeFacet.Create(new[] { tech }, stats: new RepoStats(0, 0, null, null, -3, null)),
            "facet.repo_stats", "a negative test count rejected");

        var repo = WebUrl.Create("https://github.com/tsots/folio").Value;
        var code = CodeFacet.Create(new[] { tech }, repository: repo,
            stats: new RepoStats(12, 2, "C#", new DateOnly(2026, 8, 29), 528, 116));

        Check.Ok(code, "a code facet with repository statistics accepted");
        Check.True(code.Value.Kind == FacetKind.Code, "a code facet reports its kind");
    }

    private static void AttachmentRules()
    {
        var game = GameFacet.Create("Unity", Web, ReleaseStatus.Prototype).Value;
        var code = CodeFacet.Create(new[] { TechnologyId.New() }).Value;

        Check.Ok(NewItem().AddFacet(game), "a facet attaches to a work item");

        var item = NewItem();
        item.AddFacet(game);
        Check.Fails(item.AddFacet(GameFacet.Create("Godot", Web, ReleaseStatus.Demo).Value),
            "work.facet_duplicate", "a second facet of the same kind rejected");

        // The pair that makes one item readable by two audiences without duplicating it.
        Check.Ok(item.AddFacet(code), "a code facet joins a game facet on the same item");
        Check.True(item.Facets.Count == 2, "an item carries both facets");
        Check.True(item.Has(FacetKind.Code) && item.Has(FacetKind.Game),
            "an item reports each kind it carries");
        Check.True(item.Facet<GameFacet>()?.Engine == "Unity",
            "a facet is retrieved by its type without a cast");
        Check.True(item.Facet<WorkFacet>() is not null,
            "retrieving by the base type returns one facet rather than throwing");

        Check.Ok(item.SetFacet(GameFacet.Create("Godot", Web, ReleaseStatus.Demo).Value),
            "setting a facet replaces the one already there");
        Check.True(item.Facets.Count == 2 && item.Facet<GameFacet>()!.Engine == "Godot",
            "replacing a facet neither duplicates nor drops it");

        Check.Ok(item.RemoveFacet(FacetKind.Code), "a facet detaches");
        Check.Fails(item.RemoveFacet(FacetKind.Code),
            "work.facet_not_found", "detaching a facet that is not there rejected");

        Check.Fails(NewItem().ReplaceFacets(new WorkFacet[]
            {
                GameFacet.Create("Unity", Web, ReleaseStatus.Prototype).Value,
                GameFacet.Create("Godot", Web, ReleaseStatus.Demo).Value
            }),
            "work.facet_duplicate", "replacing with two facets of one kind rejected");

        Check.Ok(NewItem().ReplaceFacets(new WorkFacet[] { game, code }),
            "replacing with one facet of each kind accepted");
    }

    private static WorkItem NewItem() =>
        WorkItem.Create(
            PortfolioId.New(), "Subtitle translator", "A Chrome extension.",
            Slug.Create("subtitle-translator").Value,
            DateRange.Create(new DateOnly(2025, 4, 1), null).Value,
            new[] { DisciplineId.New() }).Value;
}
