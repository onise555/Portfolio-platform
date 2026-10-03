using Folio.Domain.Common;
using Folio.Domain.Pages;
using Folio.Domain.Presentation;
using Folio.Domain.Taxonomy;
using Folio.Domain.Work;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>The site's remaining stable error codes (taxonomy, pages, themes), each provoked once (BUILD-PLAN C45).</summary>
public static class SiteErrorTests
{
    public static void Run()
    {
        Check.Section("Site / Error codes");

        Check.Fails(Discipline.Create("Engineering", Slug.Create("engineering").Value, -1), "taxonomy.order", "negative discipline order rejected");

        var pid = PortfolioId.New();
        var page = Page.Create(pid, PageKind.Privacy, Slug.Create("privacy").Value, "Privacy").Value;
        var body = Some.Markdown();
        var tooMany = Enumerable.Range(0, Page.MaxBlocks + 1).Select(i => (ContentBlock)RichTextBlock.Create(i, body).Value).ToList();
        Check.Fails(page.ReplaceBlocks(tooMany), "page.blocks_limit", "61 blocks on a page rejected");
        Check.Fails(PageTranslation.Create("ka", "კონფიდენციალურობა", tooMany), "page.blocks_limit", "61 blocks on a translated page rejected");

        var theme = ThemeTests.BuildNoir(pid);
        Check.Fails(theme.Rename("  "), "theme.name", "blank theme name rejected");
        Check.Fails(theme.Rename(new string('n', 61)), "theme.name", "61-character theme name rejected");
    }
}
