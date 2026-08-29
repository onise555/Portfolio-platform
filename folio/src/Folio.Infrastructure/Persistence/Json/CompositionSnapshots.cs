using Folio.Domain.Composition;

namespace Folio.Infrastructure.Persistence.Json;

public sealed record SpringSnap(decimal Mass, decimal Stiffness, decimal Damping, decimal InitialVelocity);
public sealed record EasingSnap(EasingKind Kind, IReadOnlyList<decimal>? Bezier, SpringSnap? Spring);
public sealed record KeyframeSnap(decimal At, decimal Value, EasingSnap? Easing);
public sealed record TrackSnap(AnimatableProperty Property, IReadOnlyList<KeyframeSnap> Keyframes, int DurationMs, int DelayMs);
public sealed record StaggerSnap(int StepMs, StaggerFrom From, StaggerOrder Order);
public sealed record ScrollSnap(decimal Start, decimal End, bool Scrub, bool Pin, bool Snap);
public sealed record MotionSnap(MotionTrigger Trigger, IReadOnlyList<TrackSnap> Tracks, StaggerSnap? Stagger, ScrollSnap? Scroll, MotionSnap? Fallback);
public sealed record GridSnap(int Columns, int GapPx, bool AutoFit, bool FlowDense);
public sealed record CarouselSnap(CarouselAxis Axis, bool Loop, SnapAlign SnapAlign, int PerspectivePx, decimal Depth, int? AutoplayMs, decimal DragInertia, decimal TiltDeg);
public sealed record SceneSnap(int Fov, decimal ParallaxDepth, int LayerCount, decimal CameraDistance);
public sealed record StickySnap(int TopOffsetPx);
public sealed record ResponsiveSnap(Breakpoint Breakpoint, LayoutSnap Layout);
public sealed record LayoutSnap(LayoutPrimitive Primitive, GridSnap? Grid, CarouselSnap? Carousel, SceneSnap? Scene, StickySnap? Sticky, IReadOnlyList<ResponsiveSnap> Responsive);
public sealed record StyleSnap(SemanticTag Tag, int? FontStep, ColorRole? TextRole, ColorRole? BackgroundRole, int? PaddingStep, int? MarginStep, int? RadiusStep, int? ShadowStep, int? MaxWidthPx, Alignment? Align);

public static class CompositionMap
{
    public static EasingSnap From(Easing e) =>
        new(e.Kind, e.CubicBezier, e.Spring is null ? null
            : new SpringSnap(e.Spring.Mass, e.Spring.Stiffness, e.Spring.Damping, e.Spring.InitialVelocity));

    public static Easing To(EasingSnap s) => s.Kind switch
    {
        EasingKind.Linear => Easing.Linear,
        EasingKind.Standard => Easing.Standard,
        EasingKind.Emphasized => Easing.Emphasized,
        EasingKind.Custom => Easing.Custom(s.Bezier!).Value,
        EasingKind.Spring => Easing.OfSpring(
            SpringSpec.Create(s.Spring!.Mass, s.Spring.Stiffness, s.Spring.Damping, s.Spring.InitialVelocity).Value).Value,
        _ => throw new InvalidOperationException($"Unknown easing kind {s.Kind}.")
    };

    public static KeyframeSnap From(Keyframe k) =>
        new(k.AtProgress, k.Value, k.Easing is null ? null : From(k.Easing));

    public static Keyframe To(KeyframeSnap s) =>
        Keyframe.Create(s.At, s.Value, s.Easing is null ? null : To(s.Easing)).Value;

    public static TrackSnap From(MotionTrack t) =>
        new(t.Property, t.Keyframes.Select(From).ToList(), t.Duration.Milliseconds, t.Delay.Milliseconds);

    public static MotionTrack To(TrackSnap s) =>
        MotionTrack.Create(s.Property, s.Keyframes.Select(To).ToList(),
            Duration.Create(s.DurationMs).Value, Delay.Create(s.DelayMs).Value).Value;

    public static MotionSnap? From(MotionSpec? m) => m is null ? null
        : new MotionSnap(m.Trigger, m.Tracks.Select(From).ToList(),
            m.Stagger is null ? null : new StaggerSnap(m.Stagger.Step.Milliseconds, m.Stagger.From, m.Stagger.Order),
            m.Scroll is null ? null : new ScrollSnap(m.Scroll.StartOffset, m.Scroll.EndOffset, m.Scroll.Scrub, m.Scroll.Pin, m.Scroll.Snap),
            From(m.ReducedMotionFallback));

    public static MotionSpec? To(MotionSnap? s) => s is null ? null
        : MotionSpec.Create(s.Trigger, s.Tracks.Select(To).ToList(),
            s.Stagger is null ? null : StaggerSpec.Create(Duration.Create(s.Stagger.StepMs).Value, s.Stagger.From, s.Stagger.Order).Value,
            s.Scroll is null ? null : ScrollBinding.Create(s.Scroll.Start, s.Scroll.End, s.Scroll.Scrub, s.Scroll.Pin, s.Scroll.Snap).Value,
            To(s.Fallback)).Value;

    public static LayoutSnap? From(LayoutSpec? l) => l is null ? null
        : new LayoutSnap(l.Primitive,
            l.Grid is null ? null : new GridSnap(l.Grid.Columns, l.Grid.GapPx, l.Grid.AutoFit, l.Grid.FlowDense),
            l.Carousel is null ? null : new CarouselSnap(l.Carousel.Axis, l.Carousel.Loop, l.Carousel.SnapAlign,
                l.Carousel.PerspectivePx, l.Carousel.Depth, l.Carousel.AutoplayMs, l.Carousel.DragInertia, l.Carousel.TiltDeg),
            l.Scene is null ? null : new SceneSnap(l.Scene.Fov, l.Scene.ParallaxDepth, l.Scene.LayerCount, l.Scene.CameraDistance),
            l.Sticky is null ? null : new StickySnap(l.Sticky.TopOffsetPx),
            l.Responsive.Select(r => new ResponsiveSnap(r.Breakpoint, From(r.Layout)!)).ToList());

    public static LayoutSpec? To(LayoutSnap? s) => s is null ? null
        : LayoutSpec.Create(s.Primitive,
            s.Grid is null ? null : GridSpec.Create(s.Grid.Columns, s.Grid.GapPx, s.Grid.AutoFit, s.Grid.FlowDense).Value,
            s.Carousel is null ? null : CarouselSpec.Create(s.Carousel.Axis, s.Carousel.Loop, s.Carousel.SnapAlign,
                s.Carousel.PerspectivePx, s.Carousel.Depth, s.Carousel.AutoplayMs, s.Carousel.DragInertia, s.Carousel.TiltDeg).Value,
            s.Scene is null ? null : Scene3DSpec.Create(s.Scene.Fov, s.Scene.ParallaxDepth, s.Scene.LayerCount, s.Scene.CameraDistance).Value,
            s.Sticky is null ? null : StickySpec.Create(s.Sticky.TopOffsetPx).Value,
            s.Responsive.Select(r => new ResponsiveOverride(r.Breakpoint, To(r.Layout)!)).ToList()).Value;

    public static StyleSnap? From(StyleSpec? s) => s is null ? null
        : new StyleSnap(s.Tag, s.FontStep, s.TextRole, s.BackgroundRole, s.PaddingStep, s.MarginStep,
            s.RadiusStep, s.ShadowStep, s.MaxWidthPx, s.Align);

    public static StyleSpec? To(StyleSnap? s) => s is null ? null
        : StyleSpec.Create(s.Tag, s.FontStep, s.TextRole, s.BackgroundRole, s.PaddingStep, s.MarginStep,
            s.RadiusStep, s.ShadowStep, s.MaxWidthPx, s.Align).Value;
}
