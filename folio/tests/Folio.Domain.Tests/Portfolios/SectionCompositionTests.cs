using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;
using Folio.TestKit.Fixtures;

namespace Folio.Domain.Tests;

public static class SectionCompositionTests
{
    public static void Run()
    {
        Check.Section("Portfolio / sections with composition");

        var clock = new FixedClock();
        var portfolio = PortfolioTests.BuildDraft("onise-sections");

        var hoverSection = new PortfolioSection(SectionKind.Work, Slug.Create("work").Value, 0, true, null, WorkFilter.All,
            Motion: MotionFixtures.Hover());
        Check.Fails(portfolio.ReplaceSections(new[] { hoverSection }, clock),
            "portfolio.section_motion", "hover-triggered section motion rejected");

        var articleStyle = StyleSpec.Create(SemanticTag.Article, fontStep: 2,
            backgroundRole: ColorRole.Surface, paddingStep: 4, maxWidthPx: 720).Value;

        var styled = new PortfolioSection(SectionKind.Work, Slug.Create("engineering").Value, 0, true, "Selected Work",
            WorkFilter.Create(new[] { FacetKind.Code }).Value,
            Layout: LayoutSpec.Create(LayoutPrimitive.Stack).Value,
            Motion: MotionFixtures.SafeFade(),
            Style: articleStyle);
        Check.Ok(portfolio.ReplaceSections(new[] { styled }, clock), "fully styled section accepted");

        var theme = ThemeTests.BuildNoir(portfolio.Id);
        Check.Ok(portfolio.SetTheme(theme.Id, clock), "theme attached to portfolio");
        Check.True(portfolio.DomainEvents.Any(e => e is PortfolioThemeChanged),
            "theme change raised PortfolioThemeChanged");

        Faces(clock);
    }

    /// <summary>
    /// A band shown on some of the portfolio's faces - the sheet's "Home · Fullstack": a Film band
    /// on the filmmaker's Home only. Only the portfolio's own faces are named, each once; a face
    /// that goes takes its bands with it, and a band left with no face is switched off rather than
    /// shown on every face.
    /// </summary>
    private static void Faces(FixedClock clock)
    {
        Check.Section("Portfolio / a band on some faces");

        var portfolio = PortfolioTests.BuildDraft("onise-faces");
        var fullstack = Slug.Create("fullstack").Value;
        var film = Slug.Create("ai-filmmaker").Value;
        Check.Ok(portfolio.ReplaceProfessions(new[]
        {
            Profession.Create(fullstack, "Fullstack developer", null, new[] { DisciplineId.New() }, true).Value,
            Profession.Create(film, "AI filmmaker", null, new[] { DisciplineId.New() }, false).Value,
        }, clock), "two faces");

        PortfolioSection Band(string key, int order, params Slug[] faces) =>
            new(SectionKind.Work, Slug.Create(key).Value, order, true, null, WorkFilter.All, Faces: faces);

        Check.Fails(portfolio.ReplaceSections(new[] { Band("work", 0, Slug.Create("astronaut").Value) }, clock),
            "portfolio.section_face", "a face the portfolio does not have is refused");
        Check.Fails(portfolio.ReplaceSections(new[] { Band("work", 0, film, film) }, clock),
            "portfolio.section_face", "and a face named twice");

        Check.Ok(portfolio.ReplaceSections(new[] { Band("work", 0), Band("film", 1, film), Band("both", 2, film, fullstack) }, clock),
            "bands on every face, on one, on two");
        Check.True(portfolio.Sections[0].IsOnFace(fullstack) && portfolio.Sections[0].IsOnFace(film),
            "no face named is every face");
        Check.True(portfolio.Sections[1].IsOnFace(film) && !portfolio.Sections[1].IsOnFace(fullstack),
            "the Film band is on the filmmaker's Home and not the fullstack one");

        Check.Ok(portfolio.ReplaceProfessions(new[]
        {
            Profession.Create(fullstack, "Fullstack developer", null, new[] { DisciplineId.New() }, true).Value,
        }, clock), "the filmmaker face goes");
        Check.True(portfolio.Sections[1] is { IsVisible: false, Faces.Count: 0 },
            "a band whose only face went is switched off, not shown on every face");
        Check.True(portfolio.Sections[2] is { IsVisible: true } both && both.Faces!.SequenceEqual(new[] { fullstack }),
            "a band on two keeps the face that is left");
        Check.True(portfolio.Sections[0] is { IsVisible: true, Faces.Count: 0 }, "and a band on every face is untouched");
    }
}
