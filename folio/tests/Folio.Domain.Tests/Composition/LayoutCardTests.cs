using Folio.Domain.Composition;
using Folio.TestKit;
using Folio.TestKit.Fixtures;

namespace Folio.Domain.Tests;

public static class LayoutCardTests
{
    public static void Run()
    {
        Check.Section("Composition / Layout & Card");

        Check.Fails(GridSpec.Create(13, 16), "grid.columns", "13-column grid rejected");
        Check.Fails(LayoutSpec.Create(LayoutPrimitive.Grid), "layout.spec_missing", "grid without GridSpec rejected");
        Check.Fails(LayoutSpec.Create(LayoutPrimitive.Stack, grid: GridSpec.Create(3, 16).Value),
            "layout.spec_orphan", "orphan GridSpec on Stack rejected");
        Check.Ok(LayoutSpec.Create(LayoutPrimitive.Stack), "bare stack layout accepted");

        var baseGrid = LayoutSpec.Create(LayoutPrimitive.Grid, grid: GridSpec.Create(3, 24).Value).Value;
        var mdOverride = LayoutSpec.Create(LayoutPrimitive.Grid, grid: GridSpec.Create(2, 16).Value).Value;
        Check.Fails(
            LayoutSpec.Create(LayoutPrimitive.Grid, grid: GridSpec.Create(4, 24).Value,
                responsive: new[] { new ResponsiveOverride(Breakpoint.Md, mdOverride), new ResponsiveOverride(Breakpoint.Md, baseGrid) }),
            "layout.responsive_duplicate", "duplicate breakpoint override rejected");

        var nested = LayoutSpec.Create(LayoutPrimitive.Grid, grid: GridSpec.Create(2, 16).Value,
            responsive: new[] { new ResponsiveOverride(Breakpoint.Sm, mdOverride) }).Value;
        Check.Fails(
            LayoutSpec.Create(LayoutPrimitive.Grid, grid: GridSpec.Create(4, 24).Value,
                responsive: new[] { new ResponsiveOverride(Breakpoint.Md, nested) }),
            "layout.responsive_nested", "nested responsive overrides rejected");

        var aspect = AspectRatio.Create(16, 9).Value;
        var sizing = Sizing.Create(280, 480).Value;
        Check.Fails(Sizing.Create(20, 480), "sizing.range", "sub-40px sizing rejected");
        Check.Fails(
            CardSpec.Create(CardShell.Elevated, aspect, MediaFit.Cover,
                new[] { CardSlot.Media, CardSlot.Summary }, sizing),
            "card.title_required", "card without Title slot rejected");
        Check.Fails(
            CardSpec.Create(CardShell.Elevated, aspect, MediaFit.Cover,
                new[] { CardSlot.Title, CardSlot.Title }, sizing),
            "card.slots_duplicate", "duplicate card slots rejected");
        Check.Fails(
            CardSpec.Create(CardShell.Elevated, aspect, MediaFit.Cover,
                new[] { CardSlot.Title }, sizing, hover: MotionFixtures.SafeFade()),
            "card.hover_trigger", "hover motion with wrong trigger rejected");
        Check.Ok(
            CardSpec.Create(CardShell.Glass, aspect, MediaFit.Cover,
                new[] { CardSlot.Media, CardSlot.Title, CardSlot.Tags }, sizing, enter: MotionFixtures.SafeFade()),
            "well-formed card accepted");
    }
}
