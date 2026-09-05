using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Search;
using Folio.TestKit;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// Search finds a piece by what it is made of, not only by what its owner wrote about it.
///
/// <para>The index searched the title and the summary and nothing else, so the single most
/// likely query on an engineering portfolio - a language or a tool by name - answered from
/// prose. A Unity game whose C# sits in its <c>CodeFacet.TechStack</c>, which is where a Unity
/// game's C# belongs, came back empty unless those two characters happened to appear in a
/// sentence. Every assertion here is made against the database so a predicate that stopped
/// translating would fail rather than quietly fall back to filtering in memory.</para>
/// </summary>
public static class SearchTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Search / the taxonomy is searchable, not just the prose");

        var csharp = Technology.Create("C#", "csharp", TechCategory.Language).Value;
        var resolve = Tool.Create("DaVinci Resolve", "davinci-resolve", ToolCategory.VideoEditing).Value;
        var retro = Tag.Create("Retro", "retro").Value;

        await using (var db = harness.NewContext())
        {
            db.Technologies.Add(csharp);
            db.Tools.Add(resolve);
            db.Tags.Add(retro);

            // Three published pieces whose title and summary say nothing about the term each is
            // found by. That is the point: if any of these could be found from its prose the
            // test would pass with the old predicate.
            var game = Published(portfolioId, clock, "Ability Forge", "a-forge",
                "A twin-stick prototype with a shared ability registry.",
                CodeFacet.Create(new[] { csharp.Id }).Value);

            var film = Published(portfolioId, clock, "Nine Minutes", "nine-minutes",
                "A short about a night shift that will not end.",
                FilmFacet.Create(
                    FilmFormat.ShortFilm, ProductionRole.Editor, tools: new[] { resolve.Id }).Value);

            var poster = Published(portfolioId, clock, "Fair Weather", "fair-weather",
                "A screen-printed series for a summer programme.",
                DesignFacet.Create(DisciplineId.New()).Value);
            poster.ReplaceTags(new[] { retro.Id });

            // And one that carries the technology but was never published. The taxonomy is a new
            // way in; it must not become a way around the publication state.
            var draft = WorkItem.Create(portfolioId, "Unfinished", "Not for anyone yet.",
                Slug.Create("unfinished").Value,
                DateRange.Create(new DateOnly(2026, 2, 1), null).Value,
                new[] { DisciplineId.New() }).Value;
            draft.SetFacet(CodeFacet.Create(new[] { csharp.Id }).Value);

            db.WorkItems.AddRange(game, film, poster, draft);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var index = new SqlSearchIndex(db);

            var byLanguage = await index.Search(portfolioId, "C#", PageRequest.Default, default);

            Check.True(byLanguage.Items.Any(h => h.Title == "Ability Forge"),
                "a technology inside a facet is findable by name");
            Check.True(byLanguage.TotalCount == byLanguage.Items.Count,
                $"the count and the page agree ({byLanguage.TotalCount} vs {byLanguage.Items.Count})");
            Check.True(!byLanguage.Items.Any(h => h.Title == "Unfinished"),
                "and an unpublished item is still not a search result");

            var byTool = await index.Search(portfolioId, "resolve", PageRequest.Default, default);
            Check.True(byTool.Items.Any(h => h.Title == "Nine Minutes"),
                "a tool inside a facet is findable by name");

            var byTag = await index.Search(portfolioId, "retro", PageRequest.Default, default);
            Check.True(byTag.Items.Any(h => h.Title == "Fair Weather"),
                "a tag is findable by name");

            var byTitle = await index.Search(portfolioId, "Ability Forge", PageRequest.Default, default);
            Check.True(byTitle.Items.Count == 1 && byTitle.Items[0].Title == "Ability Forge",
                "and the prose still answers what it always answered");

            // A name that belongs to no work item, no technology, no tool and no tag. Widening a
            // predicate with three OR-ed EXISTS clauses is exactly the change that starts
            // matching everything, and nothing above would notice.
            var nothing = await index.Search(portfolioId, "zznotathing", PageRequest.Default, default);
            Check.True(nothing.TotalCount == 0,
                $"a term nothing carries returns nothing ({nothing.TotalCount} hits)");
        }
    }

    private static WorkItem Published(
        PortfolioId portfolioId, FixedClock clock,
        string title, string slug, string summary, WorkFacet facet)
    {
        var item = WorkItem.Create(portfolioId, title, summary, Slug.Create(slug).Value,
            DateRange.Create(new DateOnly(2026, 1, 1), null).Value,
            new[] { DisciplineId.New() }).Value;

        item.SetCover(MediaId.New());
        item.ReplaceBlocks(new ContentBlock[]
        {
            RichTextBlock.Create(0, Markdown.Create("## A page with words on it.").Value).Value
        });
        item.SetFacet(facet);

        // Checked rather than assumed. Publishing has four preconditions and this helper builds a
        // draft that meets them; if a fifth is added, every assertion below would otherwise go on
        // passing against a portfolio in which nothing is published and nothing can be found.
        Check.Ok(item.Publish(clock), $"the fixture item \"{title}\" publishes");
        return item;
    }
}
