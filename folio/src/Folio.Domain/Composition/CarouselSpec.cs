using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record CarouselSpec
{
    private CarouselSpec(
        CarouselAxis axis, bool loop, SnapAlign snapAlign, int perspectivePx,
        decimal depth, int? autoplayMs, decimal dragInertia, decimal tiltDeg)
    {
        Axis = axis;
        Loop = loop;
        SnapAlign = snapAlign;
        PerspectivePx = perspectivePx;
        Depth = depth;
        AutoplayMs = autoplayMs;
        DragInertia = dragInertia;
        TiltDeg = tiltDeg;
    }

    public CarouselAxis Axis { get; }
    public bool Loop { get; }
    public SnapAlign SnapAlign { get; }
    public int PerspectivePx { get; }
    public decimal Depth { get; }
    public int? AutoplayMs { get; }
    public decimal DragInertia { get; }
    public decimal TiltDeg { get; }

    public static Result<CarouselSpec> Create(
        CarouselAxis axis, bool loop, SnapAlign snapAlign, int perspectivePx,
        decimal depth, int? autoplayMs, decimal dragInertia, decimal tiltDeg)
    {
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
        return Result<CarouselSpec>.Ok(new CarouselSpec(axis, loop, snapAlign, perspectivePx, depth, autoplayMs, dragInertia, tiltDeg));
    }
}
