using Folio.Application.Portfolios;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// A skill written from the portfolio itself: pick a technology, and the pieces that use it fill
/// the evidence, the practices, a tier and a level - never Expert, which is the owner's claim.
/// </summary>
public static class SkillSuggestionUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();
        var owner = Some.User().WithEmail("skills-owner@example.com").Build();
        var stranger = Some.User().WithEmail("skills-stranger@example.com").Build();
        w.Users.Items[owner.Id] = owner;
        w.Users.Items[stranger.Id] = stranger;

        var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("skills").Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;

        var unity = TechnologyId.New();
        var csharp = TechnologyId.New();
        var game = DisciplineId.New();

        var lantern = Some.WorkItem().In(portfolio.Id).At("lantern-run").Titled("Lantern Run").Published(w.Clock).Build();
        lantern.SetFacet(CodeFacet.Create(new[] { unity, csharp }).Value);
        lantern.ReplaceDisciplines(new[] { game });
        var draft = Some.WorkItem().In(portfolio.Id).At("tide").Titled("Tide").Build();
        draft.SetFacet(CodeFacet.Create(new[] { unity }).Value);
        draft.ReplaceDisciplines(new[] { game });
        var other = Some.WorkItem().In(portfolio.Id).At("ledger").Titled("Ledger").Published(w.Clock).Build();
        other.SetFacet(CodeFacet.Create(new[] { csharp }).Value);
        foreach (var item in new[] { lantern, draft, other }) w.Work.Items[item.Id] = item;

        var period = DateRange.Create(new DateOnly(2021, 1, 1), new DateOnly(2023, 1, 1)).Value;
        portfolio.ReplaceExperience(new[]
        {
            ExperienceEntry.Create("Unity Developer", "Freelance", period, technologies: new[] { unity }).Value,
        }, w.Clock);

        Check.Section("Skills / written from the pieces that use it");

        var suggest = new SuggestSkillHandler(w.Portfolios, w.Work);
        Check.Fails(await suggest.Handle(new SuggestSkillQuery(stranger.Id.Value, portfolio.Id.Value, unity.Value), default),
            "portfolio.forbidden", "only the owner asks: the skills are theirs");

        var forUnity = await suggest.Handle(new SuggestSkillQuery(owner.Id.Value, portfolio.Id.Value, unity.Value), default);
        Check.True(forUnity.IsSuccess && forUnity.Value.Evidence.SequenceEqual(new[] { lantern.Id.Value, draft.Id.Value }),
            "the pieces whose code names it are its evidence, the published one first");
        Check.True(forUnity.Value.DisciplineIds.SequenceEqual(new[] { game.Value }), "their practice is the skill's");
        Check.True(forUnity.Value is { Tier: "Primary", Level: "Proficient", Pieces: 2 },
            "two pieces make it a lead skill, Proficient - Advanced takes three published, Expert is never offered");
        Check.True(forUnity.Value.Jobs.SequenceEqual(new[] { "Unity Developer · Freelance" }), "and the job that lists it is named");

        // A game names its engine as a word, not an id: "Unity 6" is still Unity.
        var engine = Folio.Domain.Taxonomy.Technology.Create("Godot", "godot", Folio.Domain.Taxonomy.TechCategory.Framework).Value;
        w.Technologies.Items[engine.Id] = engine;
        var jam = Some.WorkItem().In(portfolio.Id).At("jam").Titled("Jam").Build();
        jam.SetFacet(GameFacet.Create("Godot 4", new[] { Platform.Web }, ReleaseStatus.Prototype).Value);
        w.Work.Items[jam.Id] = jam;
        var byEngine = await new SuggestSkillHandler(w.Portfolios, w.Work, w.Technologies, w.Tools)
            .Handle(new SuggestSkillQuery(owner.Id.Value, portfolio.Id.Value, engine.Id.Value), default);
        Check.True(byEngine.Value.Evidence.SequenceEqual(new[] { jam.Id.Value }),
            "a game built in it counts by its engine's name, version and all");

        var nothing = await suggest.Handle(new SuggestSkillQuery(owner.Id.Value, portfolio.Id.Value, Guid.NewGuid()), default);
        Check.True(nothing.IsSuccess && nothing.Value is { Pieces: 0, Level: null, Tier: "Secondary" } && nothing.Value.Evidence.Count == 0,
            "a technology nothing uses suggests nothing to claim");
    }
}
