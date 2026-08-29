using Folio.Domain.Composition;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class StyleTests
{
    public static void Run()
    {
        Check.Section("Composition / Style spec");

        Check.Fails(StyleSpec.Create(fontStep: 12), "style.font_step", "font step above scale rejected");
        Check.Fails(StyleSpec.Create(maxWidthPx: 100), "style.max_width", "sub-240px max width rejected");
        Check.Fails(StyleSpec.Create(textRole: ColorRole.Text, backgroundRole: ColorRole.Text),
            "style.same_role", "same text/background role rejected");

        var articleStyle = StyleSpec.Create(SemanticTag.Article, fontStep: 2,
            backgroundRole: ColorRole.Surface, paddingStep: 4, radiusStep: 2, maxWidthPx: 720).Value;
        Check.True(articleStyle.Tag == SemanticTag.Article, "article tag stored");

        var aspect = AspectRatio.Create(16, 9).Value;
        var sizing = Sizing.Create(280, 480).Value;
        Check.Fails(CardSpec.Create(CardShell.Flat, aspect, MediaFit.Cover,
                new[] { CardSlot.Title }, sizing, titleFontStep: 12),
            "card.font_step", "card title font step above scale rejected");
    }
}
