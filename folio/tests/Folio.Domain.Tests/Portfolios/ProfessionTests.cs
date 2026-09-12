using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// A profession is the thesis as data: a name, a line, and the disciplines that version of the
/// portfolio shows. These are the rules that keep Home able to answer "which one?".
/// </summary>
public static class ProfessionTests
{
    public static void Run()
    {
        Check.Section("Portfolio / professions - the faces of one portfolio");
        Rules();
        OneDefault();
    }

    private static void Rules()
    {
        var backend = DisciplineId.New();
        var frontend = DisciplineId.New();
        var slug = Slug.Create("fullstack").Value;

        Check.Fails(Profession.Create(slug, "  ", null, new[] { backend }, true),
            "profession.title", "a profession needs a title");
        Check.Fails(Profession.Create(slug, new string('x', 61), null, new[] { backend }, true),
            "profession.title", "a title longer than 60 is refused");
        Check.Fails(Profession.Create(slug, "Fullstack developer", new string('h', 161), new[] { backend }, true),
            "profession.headline", "a headline longer than 160 is refused");
        Check.Fails(Profession.Create(slug, "Fullstack developer", null, Array.Empty<DisciplineId>(), true),
            "profession.disciplines", "a profession with no discipline shows nothing, and is refused");
        Check.Fails(Profession.Create(slug, "Fullstack developer", null, new[] { backend, backend }, true),
            "profession.disciplines_duplicate", "a discipline listed twice is refused");

        var fullstack = Profession.Create(slug, " Fullstack developer ", "  ", new[] { backend, frontend }, true);
        Check.Ok(fullstack, "backend and frontend, in that order, make a fullstack developer");
        Check.True(fullstack.Value.Title == "Fullstack developer" && fullstack.Value.Headline is null,
            "the title is trimmed and a blank headline is stored as none");
        Check.True(fullstack.Value.Disciplines[0] == backend,
            "the disciplines keep their order - the first is the one the profession is named for");
    }

    private static void OneDefault()
    {
        var clock = new FixedClock();
        var portfolio = PortfolioTests.BuildDraft();
        var backend = DisciplineId.New();
        var game = DisciplineId.New();
        var film = DisciplineId.New();

        Profession Make(string slug, string title, bool isDefault, params DisciplineId[] ids) =>
            Profession.Create(Slug.Create(slug).Value, title, null, ids, isDefault).Value;

        Check.True(portfolio.Professions.Count == 0 && portfolio.DefaultProfession is null,
            "a new portfolio has no professions - it has one face and shows all of it");

        Check.Fails(portfolio.ReplaceProfessions(new[]
        {
            Make("fullstack", "Fullstack developer", true, backend),
            Make("fullstack", "Fullstack again", false, game),
        }, clock), "portfolio.professions_duplicate", "two professions at one slug are refused");

        Check.Fails(portfolio.ReplaceProfessions(new[]
        {
            Make("fullstack", "Fullstack developer", true, backend),
            Make("game", "Game developer", true, game),
        }, clock), "portfolio.professions_default", "two defaults are refused - Home cannot show two portfolios");

        Check.Ok(portfolio.ReplaceProfessions(new[]
        {
            Make("fullstack", "Fullstack developer", false, backend),
            Make("game", "Game developer", false, game),
            Make("film", "Film director", false, film),
        }, clock), "three professions with no default are accepted");
        Check.True(portfolio.DefaultProfession?.Slug.Value == "fullstack",
            "and the first becomes the default, so Home always has an answer");

        Check.Ok(portfolio.ReplaceProfessions(new[]
        {
            Make("fullstack", "Fullstack developer", false, backend),
            Make("everything", "Engineer, game developer, film-maker", true, backend, game, film),
        }, clock), "a profession may span every discipline");
        Check.True(portfolio.DefaultProfession?.Slug.Value == "everything",
            "and the one the owner marked is the default, not the first");

        var nine = Enumerable.Range(0, 9).Select(i => Make($"profession-{i}", $"Profession {i}", false, backend)).ToList();
        Check.Fails(portfolio.ReplaceProfessions(nine, clock), "portfolio.professions_limit", "nine are too many");
    }
}
