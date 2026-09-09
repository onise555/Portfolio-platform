using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Composition;

namespace Folio.Application.Contracts;

/// <summary>
/// Translates the editor payload into domain specs. Every step goes through a domain factory,
/// so a payload that would produce an inaccessible design — motion with no reduced-motion
/// fallback, a grid without a grid spec — is rejected here with the exact invariant that failed,
/// rather than stored and discovered later in a browser.
/// </summary>
public static class CompositionMapper
{
    public static Result<Easing> ToDomain(EasingDto d)
    {
        switch (d.Kind?.Trim().ToLowerInvariant())
        {
            case "linear": return Result<Easing>.Ok(Easing.Linear);
            case "standard" or null or "": return Result<Easing>.Ok(Easing.Standard);
            case "emphasized": return Result<Easing>.Ok(Easing.Emphasized);
            case "custom":
                return d.Bezier is null
                    ? Result<Easing>.Fail(new Error("easing.bezier_length", "Custom easing needs 4 bezier values."))
                    : Easing.Custom(d.Bezier);
            case "spring":
                {
                    if (d.Spring is null)
                        return Result<Easing>.Fail(new Error("easing.spring_params", "Spring easing needs spring parameters."));
                    var spring = SpringSpec.Create(d.Spring.Mass, d.Spring.Stiffness, d.Spring.Damping, d.Spring.InitialVelocity);
                    return spring.IsFailure ? Result<Easing>.Fail(spring.Error) : Easing.OfSpring(spring.Value);
                }
            default:
                return Result<Easing>.Fail(new Error("easing.kind", $"Unknown easing kind '{d.Kind}'."));
        }
    }

    public static Result<MotionSpec> ToDomain(MotionSpecDto d)
    {
        var trigger = Mapping.ToEnum<MotionTrigger>(d.Trigger, "motion.trigger");
        if (trigger.IsFailure) return Result<MotionSpec>.Fail(trigger.Error);

        var tracks = Mapping.All(d.Tracks, track =>
        {
            var property = Mapping.ToEnum<AnimatableProperty>(track.Property, "motion.property");
            if (property.IsFailure) return Result<MotionTrack>.Fail(property.Error);

            var duration = Duration.Create(track.DurationMs);
            if (duration.IsFailure) return Result<MotionTrack>.Fail(duration.Error);

            var delay = Delay.Create(track.DelayMs);
            if (delay.IsFailure) return Result<MotionTrack>.Fail(delay.Error);

            var keyframes = Mapping.All(track.Keyframes, kf =>
            {
                if (kf.Easing is null) return Keyframe.Create(kf.At, kf.Value);
                var easing = ToDomain(kf.Easing);
                return easing.IsFailure
                    ? Result<Keyframe>.Fail(easing.Error)
                    : Keyframe.Create(kf.At, kf.Value, easing.Value);
            });
            if (keyframes.IsFailure) return Result<MotionTrack>.Fail(keyframes.Error);

            return MotionTrack.Create(property.Value, keyframes.Value, duration.Value, delay.Value);
        });
        if (tracks.IsFailure) return Result<MotionSpec>.Fail(tracks.Error);

        StaggerSpec? stagger = null;
        if (d.Stagger is not null)
        {
            var step = Duration.Create(d.Stagger.StepMs);
            if (step.IsFailure) return Result<MotionSpec>.Fail(step.Error);

            var from = Mapping.ToEnum<StaggerFrom>(d.Stagger.From, "stagger.from");
            if (from.IsFailure) return Result<MotionSpec>.Fail(from.Error);

            var order = Mapping.ToEnum<StaggerOrder>(d.Stagger.Order, "stagger.order");
            if (order.IsFailure) return Result<MotionSpec>.Fail(order.Error);

            var built = StaggerSpec.Create(step.Value, from.Value, order.Value);
            if (built.IsFailure) return Result<MotionSpec>.Fail(built.Error);
            stagger = built.Value;
        }

        ScrollBinding? scroll = null;
        if (d.Scroll is not null)
        {
            var built = ScrollBinding.Create(d.Scroll.Start, d.Scroll.End, d.Scroll.Scrub, d.Scroll.Pin, d.Scroll.Snap);
            if (built.IsFailure) return Result<MotionSpec>.Fail(built.Error);
            scroll = built.Value;
        }

        MotionSpec? fallback = null;
        if (d.ReducedMotionFallback is not null)
        {
            var built = ToDomain(d.ReducedMotionFallback);
            if (built.IsFailure) return Result<MotionSpec>.Fail(built.Error);
            fallback = built.Value;
        }

        return MotionSpec.Create(trigger.Value, tracks.Value, stagger, scroll, fallback);
    }

    public static Result<LayoutSpec> ToDomain(LayoutSpecDto d)
    {
        var primitive = Mapping.ToEnum<LayoutPrimitive>(d.Primitive, "layout.primitive");
        if (primitive.IsFailure) return Result<LayoutSpec>.Fail(primitive.Error);

        GridSpec? grid = null;
        if (d.Grid is not null)
        {
            var built = GridSpec.Create(d.Grid.Columns, d.Grid.GapPx, d.Grid.AutoFit, d.Grid.FlowDense);
            if (built.IsFailure) return Result<LayoutSpec>.Fail(built.Error);
            grid = built.Value;
        }

        CarouselSpec? carousel = null;
        if (d.Carousel is not null)
        {
            var axis = Mapping.ToEnum<CarouselAxis>(d.Carousel.Axis, "carousel.axis");
            if (axis.IsFailure) return Result<LayoutSpec>.Fail(axis.Error);

            var align = Mapping.ToEnum<SnapAlign>(d.Carousel.SnapAlign, "carousel.snap_align");
            if (align.IsFailure) return Result<LayoutSpec>.Fail(align.Error);

            var built = CarouselSpec.Create(axis.Value, d.Carousel.Loop, align.Value, d.Carousel.PerspectivePx,
                d.Carousel.Depth, d.Carousel.AutoplayMs, d.Carousel.DragInertia, d.Carousel.TiltDeg);
            if (built.IsFailure) return Result<LayoutSpec>.Fail(built.Error);
            carousel = built.Value;
        }

        Scene3DSpec? scene = null;
        if (d.Scene is not null)
        {
            var built = Scene3DSpec.Create(d.Scene.Fov, d.Scene.ParallaxDepth, d.Scene.LayerCount, d.Scene.CameraDistance);
            if (built.IsFailure) return Result<LayoutSpec>.Fail(built.Error);
            scene = built.Value;
        }

        StickySpec? sticky = null;
        if (d.Sticky is not null)
        {
            var built = StickySpec.Create(d.Sticky.TopOffsetPx);
            if (built.IsFailure) return Result<LayoutSpec>.Fail(built.Error);
            sticky = built.Value;
        }

        var responsive = Mapping.All(d.Responsive, o =>
        {
            var breakpoint = Mapping.ToEnum<Breakpoint>(o.Breakpoint, "layout.breakpoint");
            if (breakpoint.IsFailure) return Result<ResponsiveOverride>.Fail(breakpoint.Error);

            var layout = ToDomain(o.Layout);
            return layout.IsFailure
                ? Result<ResponsiveOverride>.Fail(layout.Error)
                : Result<ResponsiveOverride>.Ok(new ResponsiveOverride(breakpoint.Value, layout.Value));
        });
        if (responsive.IsFailure) return Result<LayoutSpec>.Fail(responsive.Error);

        return LayoutSpec.Create(primitive.Value, grid, carousel, scene, sticky, responsive.Value);
    }

    public static Result<StyleSpec> ToDomain(StyleSpecDto d)
    {
        var tag = Mapping.ToEnum<SemanticTag>(d.Tag, "style.tag");
        if (tag.IsFailure) return Result<StyleSpec>.Fail(tag.Error);

        var text = Mapping.ToOptionalEnum<ColorRole>(d.TextRole, "style.text_role");
        if (text.IsFailure) return Result<StyleSpec>.Fail(text.Error);

        var background = Mapping.ToOptionalEnum<ColorRole>(d.BackgroundRole, "style.background_role");
        if (background.IsFailure) return Result<StyleSpec>.Fail(background.Error);

        var align = Mapping.ToOptionalEnum<Alignment>(d.Align, "style.align");
        if (align.IsFailure) return Result<StyleSpec>.Fail(align.Error);

        return StyleSpec.Create(tag.Value, d.FontStep, text.Value, background.Value,
            d.PaddingStep, d.MarginStep, d.RadiusStep, d.ShadowStep, d.MaxWidthPx, align.Value);
    }

    /// <summary>
    /// The audience a section is for. Every lens name goes through the same enum mapping as the
    /// rest of the wire format, so an unknown one is a stated error rather than a section that
    /// silently addresses nobody - and <c>LensSpec.Create</c> refuses <c>None</c> in the list,
    /// because "visible only to a reader who chose nothing" is a state to fall back from, not an
    /// audience to target.
    /// </summary>
    public static Result<LensSpec> ToDomain(LensSpecDto d)
    {
        var lenses = Mapping.All(
            d.VisibleTo ?? Array.Empty<string>(),
            name => Mapping.ToEnum<Domain.Sharing.AudienceLens>(name, "lens.audience"));
        if (lenses.IsFailure) return Result<LensSpec>.Fail(lenses.Error);

        var emphasis = Mapping.ToOptionalEnum<Emphasis>(d.Emphasis, "lens.emphasis");
        if (emphasis.IsFailure) return Result<LensSpec>.Fail(emphasis.Error);

        return LensSpec.Create(lenses.Value, emphasis.Value);
    }

    /// <summary>
    /// A block's presentation. Motion goes through the same factory a section's does, so a block
    /// cannot carry an animation a section would have been refused - and <c>BlockStyle.Create</c>
    /// then refuses hover and press triggers on top of that, because a block is not a control.
    /// </summary>
    public static Result<Domain.Work.BlockStyle> ToDomain(BlockStyleDto d)
    {
        var variant = Mapping.ToEnum<BlockVariant>(d.Variant, "block.variant");
        if (variant.IsFailure) return Result<Domain.Work.BlockStyle>.Fail(variant.Error);

        var emphasis = Mapping.ToEnum<Emphasis>(d.Emphasis, "block.emphasis");
        if (emphasis.IsFailure) return Result<Domain.Work.BlockStyle>.Fail(emphasis.Error);

        MotionSpec? motion = null;
        if (d.Motion is not null)
        {
            var mapped = ToDomain(d.Motion);
            if (mapped.IsFailure) return Result<Domain.Work.BlockStyle>.Fail(mapped.Error);
            motion = mapped.Value;
        }

        StyleSpec? overrides = null;
        if (d.Overrides is not null)
        {
            var mapped = ToDomain(d.Overrides);
            if (mapped.IsFailure) return Result<Domain.Work.BlockStyle>.Fail(mapped.Error);
            overrides = mapped.Value;
        }

        LensSpec? lens = null;
        if (d.Lens is not null)
        {
            var mapped = ToDomain(d.Lens);
            if (mapped.IsFailure) return Result<Domain.Work.BlockStyle>.Fail(mapped.Error);
            lens = mapped.Value;
        }

        return Domain.Work.BlockStyle.Create(
            variant.Value, motion, emphasis.Value, d.FullBleed, overrides, lens);
    }

    // ---- domain -> wire, so the editor can load what it previously saved ----

    public static EasingDto FromDomain(Easing e) =>
        new(e.Kind.ToString(), e.CubicBezier,
            e.Spring is null ? null : new SpringDto(e.Spring.Mass, e.Spring.Stiffness, e.Spring.Damping, e.Spring.InitialVelocity));

    public static MotionSpecDto? FromDomain(MotionSpec? m) => m is null ? null
        : new MotionSpecDto(
            m.Trigger.ToString(),
            m.Tracks.Select(t => new MotionTrackDto(
                t.Property.ToString(),
                t.Keyframes.Select(k => new KeyframeDto(k.AtProgress, k.Value,
                    k.Easing is null ? null : FromDomain(k.Easing))).ToList(),
                t.Duration.Milliseconds, t.Delay.Milliseconds)).ToList(),
            m.Stagger is null ? null : new StaggerDto(m.Stagger.Step.Milliseconds, m.Stagger.From.ToString(), m.Stagger.Order.ToString()),
            m.Scroll is null ? null : new ScrollBindingDto(m.Scroll.StartOffset, m.Scroll.EndOffset, m.Scroll.Scrub, m.Scroll.Pin, m.Scroll.Snap),
            FromDomain(m.ReducedMotionFallback));

    public static LayoutSpecDto? FromDomain(LayoutSpec? l) => l is null ? null
        : new LayoutSpecDto(
            l.Primitive.ToString(),
            l.Grid is null ? null : new GridSpecDto(l.Grid.Columns, l.Grid.GapPx, l.Grid.AutoFit, l.Grid.FlowDense),
            l.Carousel is null ? null : new CarouselSpecDto(l.Carousel.Axis.ToString(), l.Carousel.Loop,
                l.Carousel.SnapAlign.ToString(), l.Carousel.PerspectivePx, l.Carousel.Depth,
                l.Carousel.AutoplayMs, l.Carousel.DragInertia, l.Carousel.TiltDeg),
            l.Scene is null ? null : new Scene3DSpecDto(l.Scene.Fov, l.Scene.ParallaxDepth, l.Scene.LayerCount, l.Scene.CameraDistance),
            l.Sticky is null ? null : new StickySpecDto(l.Sticky.TopOffsetPx),
            l.Responsive.Select(r => new ResponsiveOverrideDto(r.Breakpoint.ToString(), FromDomain(r.Layout)!)).ToList());

    public static StyleSpecDto? FromDomain(StyleSpec? s) => s is null ? null
        : new StyleSpecDto(s.Tag.ToString(), s.FontStep, s.TextRole?.ToString(), s.BackgroundRole?.ToString(),
            s.PaddingStep, s.MarginStep, s.RadiusStep, s.ShadowStep, s.MaxWidthPx, s.Align?.ToString());

    public static LensSpecDto? FromDomain(LensSpec? l) => l is null ? null
        : new LensSpecDto(l.VisibleTo.Select(v => v.ToString()).ToList(), l.Emphasis?.ToString());

    public static BlockStyleDto FromDomain(Domain.Work.BlockStyle s) =>
        new(s.Variant.ToString(), s.Emphasis.ToString(), s.FullBleed,
            FromDomain(s.Motion), FromDomain(s.Overrides), FromDomain(s.Lens));
}
