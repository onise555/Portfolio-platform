using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Sharing;
using Folio.Domain.Threads;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// Merging two taxonomy entries, as each aggregate sees it: the id swapped where it stood, the
/// order kept, the duplicate a merge creates dropped, and "nothing changed" said plainly so the
/// merge only writes what it touched.
/// </summary>
public static class RepointTests
{
    public static void Run()
    {
        Check.Section("Taxonomy merge / one id for another, order kept, duplicates gone");

        var a = TagId.New();
        var b = TagId.New();
        var c = TagId.New();

        IReadOnlyList<TagId> list = new[] { a, b, c };
        Check.True(Repoint.Ids(list, b, a).SequenceEqual(new[] { a, c }),
            "a list holding both keeps the survivor where it stood, once");
        Check.True(Repoint.Ids(list, b, TagId.New()) is { Count: 3 } swapped && swapped[0] == a && swapped[2] == c,
            "and a list holding only the source keeps its length and order");
        Check.True(ReferenceEquals(Repoint.Ids(list, TagId.New(), a), list),
            "a list without the source comes back as the same list, so nothing is written");

        var clock = new FixedClock();
        var unity = TechnologyId.New();
        var unity3d = TechnologyId.New();
        var csharp = TechnologyId.New();
        var tool = ToolId.New();
        var oldTool = ToolId.New();
        var games = DisciplineId.New();
        var gamedev = DisciplineId.New();
        var film = DisciplineId.New();

        var item = Some.WorkItem().Under(gamedev, film).Build();
        item.SetFacet(CodeFacet.Create(new[] { unity3d, csharp, unity }).Value);
        item.SetFacet(DesignFacet.Create(gamedev, tools: new[] { oldTool }).Value);
        item.ReplaceTags(new[] { b, c });

        var facetOrder = item.Facets.Select(f => f.Kind).ToList();
        Check.True(item.RepointTechnology(unity3d, unity), "a piece naming the duplicate technology changes");
        Check.True(item.Facet<CodeFacet>()!.TechStack.SequenceEqual(new[] { unity, csharp }),
            "its stack names the survivor once, where the duplicate stood");
        Check.True(item.Facets.Select(f => f.Kind).SequenceEqual(facetOrder), "and its facets keep their order");
        Check.True(!item.RepointTechnology(unity3d, unity), "a second pass finds nothing to change");

        Check.True(item.RepointTool(oldTool, tool) && item.Facet<DesignFacet>()!.Tools.Single() == tool,
            "a tool is swapped in the design facet");
        Check.True(item.RepointTag(b, a) && item.Tags.SequenceEqual(new[] { a, c }), "a tag in its tags");
        Check.True(item.RepointDiscipline(gamedev, games)
                   && item.Disciplines.SequenceEqual(new[] { games, film })
                   && item.Facet<DesignFacet>()!.Discipline == games,
            "and a practice both in its filing and in its design facet");
        Check.True(!item.RepointTag(TagId.New(), a), "an id the piece does not hold changes nothing");

        var portfolio = Some.Portfolio().Build();
        portfolio.ReplaceSkillEmphases(new[]
        {
            SkillEmphasis.Create(unity, SkillTier.Primary, "the engine I know").Value,
            SkillEmphasis.Create(csharp, SkillTier.Secondary).Value,
            SkillEmphasis.Create(unity3d, SkillTier.Secondary, "older name", disciplines: new[] { gamedev }).Value,
        }, clock);

        var job = DateRange.Create(new DateOnly(2021, 1, 1), new DateOnly(2023, 1, 1)).Value;
        portfolio.ReplaceExperience(new[]
        {
            ExperienceEntry.Create("Unity Developer", "Freelance", job, technologies: new[] { unity3d, csharp, unity }).Value,
        }, clock);

        var merged = portfolio.RepointTechnology(unity3d, unity, clock);
        Check.True(merged is { IsSuccess: true, Value: true } && portfolio.Skills.Count == 2
                   && portfolio.Skills[0] is { Note: "the engine I know", Tier: SkillTier.Primary },
            "two skills on one technology become the first, rather than a list the editor would refuse");
        Check.True(portfolio.Experience.Single().Technologies.SequenceEqual(new[] { unity, csharp }),
            "and a job's tags name the survivor once, in place of the duplicate");

        portfolio.ReplaceSkillEmphases(new[]
        {
            SkillEmphasis.Create(csharp, SkillTier.Primary, disciplines: new[] { gamedev, film }).Value,
        }, clock);
        portfolio.ReplaceProfessions(new[]
        {
            Profession.Create(Slug.Create("games").Value, "Games", null, new[] { film, gamedev }, true).Value,
        }, clock);

        Check.True(portfolio.RepointDiscipline(gamedev, games, clock) is { IsSuccess: true, Value: true },
            "a practice is swapped across the portfolio's lists");
        Check.True(portfolio.Skills.Single().Disciplines.SequenceEqual(new[] { games, film })
                   && portfolio.Professions.Single().Disciplines.SequenceEqual(new[] { film, games }),
            "in a skill and in a face of the portfolio, each where it stood");
        Check.True(portfolio.RepointDiscipline(gamedev, games, clock) is { IsSuccess: true, Value: false },
            "and a second pass reports nothing to change");

        var link = ShareLink.Create(PortfolioId.New(), "Studio", clock.UtcNow.AddDays(3), clock,
            focus: gamedev, filter: WorkFilter.Create(disciplines: new[] { gamedev }, tags: new[] { b }).Value).Value.Link;
        Check.True(link.RepointDiscipline(gamedev, games) && link.Focus == games && link.Filter.Disciplines.Single() == games,
            "a share link's focus and filter follow a merged practice");
        Check.True(link.RepointTag(b, a) && link.Filter.Tags.Single() == a, "and its filter a merged tag");

        var thread = Folio.Domain.Threads.Thread.Create(PortfolioId.New(), Slug.Create("one-argument").Value, "One argument",
            "Two pieces make the same point.", 0, new[]
            {
                ThreadEvidence.Create(WorkItemId.New(), gamedev, "The first proof.").Value,
                ThreadEvidence.Create(WorkItemId.New(), film, "The second proof.").Value,
            }).Value;
        Check.True(thread.RepointDiscipline(gamedev, games) is { IsSuccess: true, Value: true }
                   && thread.Evidence[0].Discipline == games && thread.Evidence[1].Discipline == film,
            "a throughline's proof is filed under the survivor");
    }
}
