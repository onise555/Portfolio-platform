namespace Folio.Application.Contracts;

// The wire shape of the composition system. Deliberately separate from the storage snapshots
// in Infrastructure (ADR-4): an editor's payload and a database column evolve for different
// reasons and should not be forced to move together.

public sealed record SpringDto(decimal Mass, decimal Stiffness, decimal Damping, decimal InitialVelocity = 0);

public sealed record EasingDto(string Kind, IReadOnlyList<decimal>? Bezier = null, SpringDto? Spring = null);

public sealed record KeyframeDto(decimal At, decimal Value, EasingDto? Easing = null);

public sealed record MotionTrackDto(
    string Property, IReadOnlyList<KeyframeDto> Keyframes, int DurationMs, int DelayMs = 0);

public sealed record StaggerDto(int StepMs, string From, string Order);

public sealed record ScrollBindingDto(decimal Start, decimal End, bool Scrub, bool Pin, bool Snap);

public sealed record MotionSpecDto(
    string Trigger,
    IReadOnlyList<MotionTrackDto> Tracks,
    StaggerDto? Stagger = null,
    ScrollBindingDto? Scroll = null,
    MotionSpecDto? ReducedMotionFallback = null);

public sealed record GridSpecDto(int Columns, int GapPx, bool AutoFit = false, bool FlowDense = false);

public sealed record CarouselSpecDto(
    string Axis, bool Loop, string SnapAlign, int PerspectivePx,
    decimal Depth, int? AutoplayMs, decimal DragInertia, decimal TiltDeg);

public sealed record Scene3DSpecDto(int Fov, decimal ParallaxDepth, int LayerCount, decimal CameraDistance);

public sealed record StickySpecDto(int TopOffsetPx);

public sealed record ResponsiveOverrideDto(string Breakpoint, LayoutSpecDto Layout);

public sealed record LayoutSpecDto(
    string Primitive,
    GridSpecDto? Grid = null,
    CarouselSpecDto? Carousel = null,
    Scene3DSpecDto? Scene = null,
    StickySpecDto? Sticky = null,
    IReadOnlyList<ResponsiveOverrideDto>? Responsive = null);

public sealed record StyleSpecDto(
    string Tag = "Div",
    int? FontStep = null,
    string? TextRole = null,
    string? BackgroundRole = null,
    int? PaddingStep = null,
    int? MarginStep = null,
    int? RadiusStep = null,
    int? ShadowStep = null,
    int? MaxWidthPx = null,
    string? Align = null);
