using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

public static class WorkItemPersistenceTests
{
    public static async Task<WorkItemId> Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Work item, blocks and facets");

        WorkItemId projectId;
        var coverId = MediaId.New();

        await using (var db = harness.NewContext())
        {
            var project = WorkItem.Create(portfolioId, "Subtitle Translator",
                "Chrome MV3 extension with a shared translation memory.",
                Slug.Create("subtitle-translator").Value,
                DateRange.Create(new DateOnly(2025, 4, 1), null).Value,
                new[] { DisciplineId.New() }).Value;

            project.SetCover(coverId);
            project.ReplaceBlocks(new ContentBlock[]
            {
                RichTextBlock.Create(0, Markdown.Create("## Problem\nGeorgian subtitles are rare.").Value).Value,
                CodeBlock.Create(1, "csharp", "var x = 1;", "1-1").Value,
                MetricsBlock.Create(2, new[] { new Metric("Tests", "392", null) }).Value,
                DecisionBlock.Create(3, "Why D1", "Needed shared memory", "Cloudflare D1", "Vendor lock-in").Value
            });
            // Two facets on one item: the pair that lets a Unity project answer both an
            // engineering audience and a games audience without being filed twice.
            project.ReplaceFacets(new WorkFacet[]
            {
                CodeFacet.Create(
                    new[] { TechnologyId.New() },
                    WebUrl.Create("https://github.com/onise/subtitle-translator").Value,
                    stats: new RepoStats(12, 2, "C#", new DateOnly(2026, 8, 29), 586, 116)).Value,

                GameFacet.Create("Unity", new[] { Platform.Windows, Platform.Web },
                    ReleaseStatus.GameJam,
                    engineVersion: "6000.0 LTS", renderPipeline: "URP",
                    inputs: new[] { InputMethod.KeyboardMouse },
                    jamName: "Ludum Dare 57", jamPlacement: "12 / 480",
                    playableUrl: WebUrl.Create("https://tsots.itch.io/thing").Value,
                    stores: new[] { new StorePage(Storefront.Itch, WebUrl.Create("https://tsots.itch.io/thing").Value) },
                    teamSize: 3, myRole: "Gameplay programmer",
                    systems: new[]
                    {
                        SystemNote.Create(0, "Ability system", "Cooldowns leaked across scenes",
                            "A scriptable-object registry keyed by instance", "csharp", "public sealed class Ability { }").Value,
                        SystemNote.Create(1, "Save system", "Autosave stalled the frame",
                            "Serialize on a worker, swap the file atomically").Value
                    }).Value
            });

            project.Publish(clock);

            // The same work the deleted MediaProduction subtype used to carry, now a film facet
            // on an ordinary item - which is the whole migration in four lines.
            var media = WorkItem.Create(portfolioId, "CEO Ep4", "Vertical AI drama episode.",
                Slug.Create("ceo-ep4").Value,
                DateRange.Create(new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 1)).Value,
                new[] { DisciplineId.New() }).Value;

            media.SetFacet(FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.FullProduction,
                video: MediaId.New(), duration: TimeSpan.FromMinutes(3),
                client: new ClientRef("Chris Berkenkamp")).Value);

            db.WorkItems.Add(project);
            db.WorkItems.Add(media);
            await db.SaveChangesAsync();
            projectId = project.Id;
        }

        await using (var db = harness.NewContext())
        {
            var loaded = await db.WorkItems.FirstAsync(w => w.Id == projectId);

            var project = loaded;
            Check.True(project.Facet<CodeFacet>()!.TechStack.Count == 1, "tech stack restored");
            Check.True(project.Facet<CodeFacet>()!.Repository!.Value.EndsWith("subtitle-translator", StringComparison.Ordinal),
                "repository url restored");
            Check.True(project.Blocks.Count == 4, "all four blocks restored");
            Check.True(project.Blocks[0] is RichTextBlock && project.Blocks[3] is DecisionBlock,
                "block types preserved in order");
            Check.True(((CodeBlock)project.Blocks[1]).HighlightRange == "1-1", "code block details restored");
            Check.True(project.CoverImage == coverId, "cover id restored");

            Check.True(project.Facets.Count == 2, "both facets restored");

            var code = project.Facet<CodeFacet>()!;
            Check.True(code.Stats!.PrimaryLanguage == "C#" && code.Stats.GuardrailCount == 116,
                "nested repository statistics restored");

            var game = project.Facet<GameFacet>()!;
            Check.True(game.Engine == "Unity" && game.EngineVersion == "6000.0 LTS",
                "game facet scalars restored");
            Check.True(game.Platforms.Count == 2 && game.Platforms[0] == Platform.Windows,
                "platform list restored in order");
            Check.True(game.Stores.Single().Store == Storefront.Itch,
                "store pages restored with their storefront");
            Check.True(game.JamName == "Ludum Dare 57" && game.MyRole == "Gameplay programmer",
                "the fields that keep scale honest survive a round trip");
            Check.True(game.Systems.Count == 2 && game.Systems[1].Name == "Save system",
                "nested system notes restored in order");
            Check.True(game.Systems[0].Snippet == "public sealed class Ability { }",
                "a system note snippet restored");

            // ADR-16 in the stored bytes: a discriminator and one nested branch, not a flat
            // record where every facet's fields sit beside every other facet's nulls.
            // Selected by title rather than id: SQLite stores the converted Guid in its own
            // text form, and matching that by hand would be testing the formatting, not the JSON.
            var json = await harness.ScalarAsync(
                "SELECT FacetsJson FROM WorkItems WHERE Title = 'Subtitle Translator'");
            Check.True(json!.Contains("\"Type\":\"game\"") && json.Contains("\"Game\":{"),
                "a facet is stored under its own discriminated branch");
            Check.True(!json.Contains("\"Code\":null") && !json.Contains("\"Film\""),
                "the branches a facet does not use are not written");
            Check.True(!json.Contains("\"Genre\""),
                "an unset field inside a branch is omitted rather than stored as null");

            var episode = await db.WorkItems.FirstAsync(w => w.Slug == Slug.Create("ceo-ep4").Value);
            var film = episode.Facet<FilmFacet>()!;
            Check.True(film.Client!.Name == "Chris Berkenkamp" && film.Duration == TimeSpan.FromMinutes(3),
                "film facet fields restored");

            var published = await db.WorkItems
                .Where(w => w.PortfolioId == portfolioId && w.State == PublicationState.Published)
                .CountAsync();
            Check.True(published == 1, "published filter queries in SQL, not memory");
        }

        return projectId;
    }
}
