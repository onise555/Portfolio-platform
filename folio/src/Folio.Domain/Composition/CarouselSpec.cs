using Folio.Domain.Common;

namespace Folio.Domain.Composition;

/// <summary>What the wheel does over a carousel: leave the page alone, or drive the carousel.</summary>
public enum WheelBehavior { ScrollPage, AdvanceSlides, Ignore }

public sealed record CarouselSpec
{
    private CarouselSpec(
        CarouselAxis axis, bool loop, SnapAlign snapAlign, int perspectivePx,
        decimal depth, int? autoplayMs, decimal dragInertia, decimal tiltDeg,
        WheelBehavior wheel, bool reflection, bool floorShadow, decimal dimBack, decimal frontScale)
    {
        Axis = axis;
        Loop = loop;
        SnapAlign = snapAlign;
        PerspectivePx = perspectivePx;
        Depth = depth;
        AutoplayMs = autoplayMs;
        DragInertia = dragInertia;
        TiltDeg = tiltDeg;
        Wheel = wheel;
        Reflection = reflection;
        FloorShadow = floorShadow;
        DimBack = dimBack;
        FrontScale = frontScale;
    }

    public const decimal MaxDimBack = 0.8m;
    public const decimal MaxFrontScale = 1.12m;

    public CarouselAxis Axis { get; }
    public bool Loop { get; }
    public SnapAlign SnapAlign { get; }
    public int PerspectivePx { get; }
    public decimal Depth { get; }
    public int? AutoplayMs { get; }
    public decimal DragInertia { get; }
    public decimal TiltDeg { get; }

    /// <summary>
    /// What a scroll wheel does over the carousel. The default is the one nobody complains
    /// about: the page keeps scrolling. Hijacking the wheel to advance slides traps a reader who
    /// was only passing through, which is why it has to be chosen rather than assumed.
    /// </summary>
    public WheelBehavior Wheel { get; }

    /// <summary>
    /// The material of a three-dimensional carousel - the ring on Home. A faint mirror of the
    /// front cover below it, a soft shadow on the floor under the ring, how far the covers at
    /// the back fade towards the paper, and how much the front cover grows. Each was a number the
    /// design sheet tuned by hand, which is the sign it belongs to the owner, not the stylesheet.
    /// </summary>
    public bool Reflection { get; }
    public bool FloorShadow { get; }

    /// <summary>How far the covers at the back fade: 0 is none, <see cref="MaxDimBack"/> nearly gone.</summary>
    public decimal DimBack { get; }

    /// <summary>The front cover's scale, 1 to <see cref="MaxFrontScale"/>.</summary>
    public decimal FrontScale { get; }

    public static Result<CarouselSpec> Create(
        CarouselAxis axis, bool loop, SnapAlign snapAlign, int perspectivePx,
        decimal depth, int? autoplayMs, decimal dragInertia, decimal tiltDeg,
        WheelBehavior wheel = WheelBehavior.ScrollPage,
        bool reflection = false, bool floorShadow = true, decimal dimBack = 0.55m, decimal frontScale = 1m)
    {
        if (dimBack < 0m || dimBack > MaxDimBack)
            return Result<CarouselSpec>.Fail(new Error("carousel.dim", $"Back dimming must be within [0,{MaxDimBack}]."));
        if (frontScale < 1m || frontScale > MaxFrontScale)
            return Result<CarouselSpec>.Fail(new Error("carousel.front_scale", $"Front scale must be within [1,{MaxFrontScale}]."));
        if (perspectivePx is < 0 or > 4000)
            return Result<CarouselSpec>.Fail(new Error("carousel.perspective", "Perspective must be 0..4000 px."));
        if (depth is < 0m or > 1m)
            return Result<CarouselSpec>.Fail(new Error("carousel.depth", "Depth must be within [0,1]."));
        if (autoplayMs is not null && autoplayMs is < 1000 or > 30_000)
            return Result<CarouselSpec>.Fail(new Error("carousel.autoplay", "Autoplay must be 1000..30000 ms."));
        if (dragInertia is < 0m or > 1m)
            return Result<CarouselSpec>.Fail(new Error("carousel.inertia", "Drag inertia must be within [0,1]."));
        if (tiltDeg is < 0m or > 45m)
            return Result<CarouselSpec>.Fail(new Error("carousel.tilt", "Tilt must be 0..45 degrees."));
        return Result<CarouselSpec>.Ok(new CarouselSpec(axis, loop, snapAlign, perspectivePx, depth, autoplayMs, dragInertia, tiltDeg, wheel,
            reflection, floorShadow, dimBack, frontScale));
    }
}
