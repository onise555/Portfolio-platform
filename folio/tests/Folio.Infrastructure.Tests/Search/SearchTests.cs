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
        var unity = Discipline.Create("Unity", Slug.Create("unity").Value, 0).Value;

        await using (var db = harness.NewContext())
        {
            db.Technologies.Add(csharp);
            db.Tools.Add(resolve);
            db.Tags.Add(retro);
            db.Disciplines.Add(unity);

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

            // A jam game whose engine is its discipline and nowhere in its words.
            var jam = Published(portfolioId, clock, "Lantern Run", "lantern-run",
                "Carry a light through a cave that only exists where it falls.",
                CodeFacet.Create(new[] { TechnologyId.New() }).Value, unity.Id);

            // A title that really contains a LIKE metacharacter, so escaping can be shown to
            // preserve meaning rather than merely to suppress it.
            var literal = Published(portfolioId, clock, "100% coverage", "full-coverage",
                "Every branch, and the ones that were not worth it.",
                CodeFacet.Create(new[] { TechnologyId.New() }).Value);

            // And one that carries the technology but was never published. The taxonomy is a new
            // way in; it must not become a way around the publication state.
            var draft = WorkItem.Create(portfolioId, "Unfinished", "Not for anyone yet.",
                Slug.Create("unfinished").Value,
                DateRange.Create(new DateOnly(2026, 2, 1), null).Value,
                new[] { DisciplineId.New() }).Value;
            draft.SetFacet(CodeFacet.Create(new[] { csharp.Id }).Value);

            db.WorkItems.AddRange(game, film, poster, literal, draft, jam);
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

            var byDiscipline = await index.Search(portfolioId, "unity", PageRequest.Default, default);
            Check.True(byDiscipline.Items.Any(h => h.Title == "Lantern Run"),
                "a discipline is findable by name");

            var byTitle = await index.Search(portfolioId, "Ability Forge", PageRequest.Default, default);
            Check.True(byTitle.Items.Count == 1 && byTitle.Items[0].Title == "Ability Forge",
                "and the prose still answers what it always answered");

            // The term is interpolated into a LIKE pattern, so until it was escaped its own
            // metacharacters were operators. "%%" is two characters, which clears the
            // minimum-length guard the handler applies, and expanded to a pattern matching every
            // published row - search quietly became "list everything" for an anonymous caller.
            var wildcards = await index.Search(portfolioId, "%%", PageRequest.Default, default);
            Check.True(wildcards.TotalCount == 0,
                $"a term of nothing but wildcards matches nothing, not everything ({wildcards.TotalCount} hits)");

            // Underscore is LIKE's any-single-character. "A_ility" must not find "Ability".
            var underscore = await index.Search(portfolioId, "A_ility", PageRequest.Default, default);
            Check.True(underscore.TotalCount == 0,
                $"an underscore is a character, not a wildcard ({underscore.TotalCount} hits)");

            // And on SQL Server, though not on SQLite, "[" opens a character class. Asserted here
            // too so the two providers are held to the same answer rather than to their defaults.
            var bracket = await index.Search(portfolioId, "[A-Z]bility", PageRequest.Default, default);
            Check.True(bracket.TotalCount == 0,
                $"a bracket is a character, not a range ({bracket.TotalCount} hits)");

            // Escaped, not stripped: the characters are legitimate in a title, so a piece actually
            // called "100% coverage" has to be findable by typing what it is called.
            var literal = await index.Search(portfolioId, "100%", PageRequest.Default, default);
            Check.True(literal.Items.Any(h => h.Title == "100% coverage"),
                "while a title that really contains a percent sign is found by typing it");

            // Paging over an order that is not total. Every summary here is a sentence, so a full
            // stop matches all of them; every item was published by the same FixedClock, so they
            // share a PublishedAt to the tick; and no title contains one, so the title-match key
            // is zero for every row. Both sort keys therefore tie across the whole set, which is
            // the situation a real portfolio reaches the moment the scheduled publisher puts two
            // items live together. Skip/Take over a tie is free to hand the same row to two pages
            // and no page the rest, and nothing here would have noticed.
            //
            // Said plainly, because it would be easy to mistake this for proof of the ThenBy(Id)
            // that was added to make the order total: IT IS NOT. Removing that tiebreaker and
            // running this again still passes, because SQLite happens to return these six rows in
            // a stable order anyway. The tiebreaker is there because an ORDER BY that is not total
            // makes Skip/Take undefined by the standard rather than wrong on one provider, and no
            // fixture on this harness can be made to demonstrate that reliably. What the walk
            // below does assert is the paging contract itself - no repeats, no skips - which is
            // worth having whether or not it can catch this particular cause.
            var all = await index.Search(portfolioId, ".", PageRequest.Default, default);

            var oneByOne = new List<Guid>();
            for (var number = 1; number <= all.TotalCount; number++)
            {
                var single = await index.Search(
                    portfolioId, ".", PageRequest.Of(number, 1), default);
                oneByOne.AddRange(single.Items.Select(h => h.Id));
            }

            Check.True(all.TotalCount > 1,
                $"several published items tie on both sort keys ({all.TotalCount})");

            Check.True(oneByOne.Count == oneByOne.Distinct().Count(),
                $"walking them one page at a time repeats none ({oneByOne.Count} rows, "
                + $"{oneByOne.Distinct().Count()} distinct)");

            Check.True(oneByOne.Count == all.TotalCount,
                $"and skips none ({oneByOne.Count} of {all.TotalCount})");

            // Two words, matched separately rather than as a phrase. "twin-stick" and "registry"
            // are both in one summary but nowhere near each other, so a single LIKE over the
            // joined term finds nothing - which is what every multi-word question asked of the
            // assistant used to do.
            var bothWords = await index.Search(portfolioId, "twin-stick registry", PageRequest.Default, default);
            Check.True(bothWords.Items.Any(h => h.Title == "Ability Forge"),
                $"two words match an item that contains both ({bothWords.TotalCount} hits)");

            // And every word has to match, or the second word would be decoration.
            var onlyOne = await index.Search(portfolioId, "twin-stick lighthouse", PageRequest.Default, default);
            Check.True(onlyOne.TotalCount == 0,
                $"while an item missing one of them is not a hit ({onlyOne.TotalCount} hits)");

            // The writing itself. Every fixture item's block says "A page with words on it", and
            // that sentence is in no title, no summary and no taxonomy - so before the blocks were
            // projected it was unfindable, which was true of every case study body in the system.
            var inTheWriting = await index.Search(portfolioId, "words on it", PageRequest.Default, default);

            Check.True(inTheWriting.TotalCount > 0,
                $"a phrase that exists only in a content block is found ({inTheWriting.TotalCount} hits)");

            Check.True(inTheWriting.Items.Any(h => h.Title == "Ability Forge"),
                "and the item it belongs to is the one returned");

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
        string title, string slug, string summary, WorkFacet facet, DisciplineId? discipline = null)
    {
        var item = WorkItem.Create(portfolioId, title, summary, Slug.Create(slug).Value,
            DateRange.Create(new DateOnly(2026, 1, 1), null).Value,
            new[] { discipline ?? DisciplineId.New() }).Value;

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
