using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Work;
using Folio.TestKit;
using Folio.TestKit.Fixtures;

namespace Folio.Domain.Tests;

public static class BlockTests
{
    public static void Run()
    {
        Check.Section("Content blocks");

        Check.Fails(CodeBlock.Create(0, "csharp", "var x = 1;", "12-3"),
            "block.highlight_range", "inverted highlight range rejected");

        var media = MediaId.New();
        Check.Fails(ComparisonBlock.Create(0, media, media, ComparisonMode.Slider),
            "block.same_media", "before==after comparison rejected");
        Check.Fails(MetricsBlock.Create(0, Array.Empty<Metric>()),
            "block.metrics_count", "empty metrics block rejected");
        Check.Fails(DecisionBlock.Create(0, "Choice", " ", "EF Core", "Lock-in"),
            "block.decision_fields", "blank decision field rejected");

        Check.Fails(BlockStyle.Create(BlockVariant.Default, MotionFixtures.Hover(), Emphasis.Normal, false),
            "block.style_trigger", "hover trigger on block style rejected");
    }
}
