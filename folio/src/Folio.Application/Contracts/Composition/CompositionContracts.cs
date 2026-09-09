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

/// <summary>
/// Who a section is for, on the wire.
///
/// <para>The domain has carried <c>LensSpec</c> on sections and blocks since the composition
/// system was written, the JSON column stores it, and <c>PortfolioProjection</c> filters on it -
/// but no DTO carried it and no command constructed one, so on every section that has ever
/// existed the field was null. <c>LensSpec.Create</c> was reachable from exactly one place: the
/// code that reads a value back out of the database, which nothing had ever put there. Both
/// filters were therefore unconditionally true, and the claim both specifications lead with -
/// that sections appear and disappear between Engineer and Client - could not be made to happen
/// by any request the API accepted.
/// </para>
///
/// <para>An absent or empty <c>VisibleTo</c> means everyone, matching the domain: a lens that hid
/// content by default would make adding one a way to empty a page.</para>
/// </summary>
public sealed record LensSpecDto(
    IReadOnlyList<string>? VisibleTo = null,
    string? Emphasis = null);

/// <summary>
/// How one block of a case study is presented, and who it is presented to.
///
/// <para>Every block factory in the domain has taken a <c>BlockStyle</c> since the composition
/// system was written, and every one of them defaulted it - because <c>BlockDto</c> carried no
/// style at all, so no caller in Application or Api could pass one. <c>BlockStyle</c> appeared
/// nowhere outside <c>Infrastructure/Persistence</c>: the whole type was written, stored, read
/// back, and never once constructed from a request. Every block that has ever existed is
/// <c>BlockStyle.Default</c>.</para>
///
/// <para>So this is not a lens being added. It is five capabilities becoming reachable at once -
/// the variant, the emphasis, full bleed, per-block motion, style overrides - and the lens among
/// them, which is the one that makes "an engineer sees the decision log and a client does not"
/// something a request can express rather than a sentence in a specification.</para>
/// </summary>
public sealed record BlockStyleDto(
    string Variant = "Default",
    string Emphasis = "Normal",
    bool FullBleed = false,
    MotionSpecDto? Motion = null,
    StyleSpecDto? Overrides = null,
    LensSpecDto? Lens = null);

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
