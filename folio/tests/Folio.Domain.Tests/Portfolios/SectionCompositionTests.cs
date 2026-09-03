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
    }
}
