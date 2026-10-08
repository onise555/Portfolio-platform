using Folio.Domain.Composition;
using Folio.Domain.Presentation;
using Folio.Domain.Sharing;
using Folio.TestKit;
using Folio.TestKit.Fixtures;

namespace Folio.Domain.Tests;

/// <summary>
/// Every range and shape error the composition engine can raise, provoked once each, so a
/// stable code that the catalogue lists is also one a test has seen (BUILD-PLAN C45).
/// </summary>
public static class CompositionErrorTests
{
    public static void Run()
    {
        Check.Section("Composition / Error codes");

        Check.Fails(AspectRatio.Create(0, 9), "aspect.out_of_range", "zero-width aspect rejected");
        Check.Fails(AspectRatio.Create(16, 33), "aspect.out_of_range", "33-high aspect rejected");
        Check.Fails(Delay.Create(-1), "delay.out_of_range", "negative delay rejected");
        Check.Fails(Delay.Create(Delay.MaxMs + 1), "delay.out_of_range", "delay past 10s rejected");
        Check.Fails(StickySpec.Create(401), "sticky.offset", "sticky offset past 400px rejected");

        Check.Fails(StyleSpec.Create(paddingStep: 12), "style.space_step", "padding step above scale rejected");
        Check.Fails(StyleSpec.Create(marginStep: -1), "style.space_step", "negative margin step rejected");
        Check.Fails(StyleSpec.Create(radiusStep: 8), "style.radius_step", "radius step above scale rejected");
        Check.Fails(StyleSpec.Create(shadowStep: 5), "style.shadow_step", "shadow step above scale rejected");

        var aspect = AspectRatio.Create(16, 9).Value;
        var sizing = Sizing.Create(280, 480).Value;
        Check.Fails(CardSpec.Create(CardShell.Flat, aspect, MediaFit.Cover, Array.Empty<CardSlot>(), sizing),
            "card.slots_empty", "card with no slots rejected");
        Check.Fails(CardSpec.Create(CardShell.Flat, aspect, MediaFit.Cover, new[] { CardSlot.Title }, sizing,
                enter: MotionFixtures.Hover()),
            "card.enter_trigger", "enter motion on a hover trigger rejected");
        Check.Fails(CardSpec.Create(CardShell.Flat, aspect, MediaFit.Cover, new[] { CardSlot.Title }, sizing,
                press: MotionFixtures.SafeFade()),
            "card.press_trigger", "press motion on an in-view trigger rejected");

        Check.Fails(Carousel(perspective: 4001), "carousel.perspective", "perspective past 4000px rejected");
        Check.Fails(Carousel(depth: 1.5m), "carousel.depth", "depth above 1 rejected");
        Check.Fails(Carousel(autoplay: 500), "carousel.autoplay", "autoplay under a second rejected");
        Check.Fails(Carousel(inertia: -0.1m), "carousel.inertia", "negative drag inertia rejected");
        Check.Fails(Carousel(tilt: 46m), "carousel.tilt", "tilt past 45 degrees rejected");
        Check.Fails(Carousel(dim: 0.9m), "carousel.dim", "back dimming past 0.8 rejected");
        Check.Fails(Carousel(dim: -0.1m), "carousel.dim", "negative back dimming rejected");
        Check.Fails(Carousel(frontScale: 1.2m), "carousel.front_scale", "front scale past 1.12 rejected");
        Check.Fails(Carousel(frontScale: 0.9m), "carousel.front_scale", "front scale below 1 rejected");
        Check.Ok(Carousel(), "well-formed carousel accepted");
        Check.True(Carousel().Value.FloorShadow && !Carousel().Value.Reflection && Carousel().Value.DimBack == 0.55m,
            "a carousel's material defaults to the sheet's: floor shadow on, no reflection, back dimmed 0.55");

        Check.Fails(SpanRule.Create(-1, 2), "span.index", "negative span index rejected");
        Check.Fails(SpanRule.Create(0, 13), "span.columns", "13-column span rejected");
        Check.Fails(SpanRule.Create(0, 2, rowSpan: 7), "span.rows", "7-row span rejected");
        Check.Fails(GridSpec.Create(3, 201), "grid.gap", "gap past 200px rejected");
        var tooManyRules = Enumerable.Range(0, GridSpec.MaxSpanRules + 1)
            .Select(i => SpanRule.Create(i, 1).Value).ToList();
        Check.Fails(GridSpec.Create(12, 16, spanRules: tooManyRules), "grid.span_rules", "25 span rules rejected");
        Check.Fails(GridSpec.Create(3, 16, spanRules: new[] { SpanRule.Create(0, 2).Value, SpanRule.Create(0, 1).Value }),
            "grid.span_duplicate", "two rules for one position rejected");
        Check.Fails(GridSpec.Create(3, 16, spanRules: new[] { SpanRule.Create(0, 4).Value }),
            "grid.span_overflow", "span wider than the grid rejected");

        Check.Fails(LensSpec.Create(new[] { AudienceLens.Engineer, AudienceLens.Engineer }),
            "lens.duplicate", "lens listed twice rejected");
        Check.Fails(LensSpec.Create(new[] { AudienceLens.None }),
            "lens.none_listed", "None listed as an audience rejected");

        Check.Fails(SceneLight.Create(LightKind.Point, ColorRole.Accent, 4.5m), "light.intensity", "intensity above 4 rejected");
        Check.Fails(SceneLight.Create(LightKind.Ambient, ColorRole.Accent, 1m, x: 1m),
            "light.ambient_position", "ambient light with a position rejected");
        Check.Fails(SceneLight.Create(LightKind.Point, ColorRole.Accent, 1m, z: 101m),
            "light.position", "light outside 100 scene units rejected");
        Check.Fails(Scene3DSpec.Create(19, 0.5m, 3, 10m), "scene.fov", "FOV under 20 rejected");
        Check.Fails(Scene3DSpec.Create(60, 1.1m, 3, 10m), "scene.parallax", "parallax above 1 rejected");
        Check.Fails(Scene3DSpec.Create(60, 0.5m, 9, 10m), "scene.layers", "nine layers rejected");
        Check.Fails(Scene3DSpec.Create(60, 0.5m, 3, 0m), "scene.camera", "zero camera distance rejected");
        var ambient = SceneLight.Create(LightKind.Ambient, ColorRole.Surface, 1m).Value;
        var point = SceneLight.Create(LightKind.Point, ColorRole.Accent, 1m, 1m, 1m, 1m).Value;
        Check.Fails(Scene3DSpec.Create(60, 0.5m, 3, 10m, Enumerable.Repeat(point, Scene3DSpec.MaxLights + 1).ToList()),
            "scene.lights", "seven lights rejected");
        Check.Fails(Scene3DSpec.Create(60, 0.5m, 3, 10m, new[] { ambient, ambient }),
            "scene.ambient_duplicate", "two ambient lights rejected");

        Check.Fails(RadiusScale.Create(new[] { 0, 4 }), "radius.count", "2-step radius scale rejected");
        Check.Fails(RadiusScale.Create(new[] { 0, 4, 1000 }), "radius.range", "radius past 999px rejected");
        Check.Fails(RadiusScale.Create(new[] { 0, 8, 4 }), "radius.order", "non-increasing radius rejected");
        Check.Fails(SpacingScale.Create(new[] { 4, 8, 16 }), "spacing.count", "3-step spacing scale rejected");
        Check.Fails(SpacingScale.Create(new[] { 4, 8, 16, 201 }), "spacing.range", "spacing past 200px rejected");
        Check.Fails(TypeScale.Create(new[] { 8, 12, 16, 20, 24 }), "typescale.range", "type size under 10px rejected");

        // The wheel behaviour was accepted, validated and then dropped on the floor: the private
        // constructor took it and never assigned it, so every carousel scrolled the page.
        var advancing = CarouselSpec.Create(CarouselAxis.Horizontal, loop: true, SnapAlign.Center, 1200, 0.5m, null, 0.5m, 10m, WheelBehavior.AdvanceSlides);
        Check.True(advancing.IsSuccess && advancing.Value.Wheel == WheelBehavior.AdvanceSlides,
            "a carousel keeps the wheel behaviour its owner chose");
    }

    private static Folio.Domain.Common.Result<CarouselSpec> Carousel(
        int perspective = 1200, decimal depth = 0.5m, int? autoplay = null, decimal inertia = 0.5m, decimal tilt = 10m,
        decimal dim = 0.55m, decimal frontScale = 1m) =>
        CarouselSpec.Create(CarouselAxis.Horizontal, loop: true, SnapAlign.Center, perspective, depth, autoplay, inertia, tilt,
            dimBack: dim, frontScale: frontScale);
}
