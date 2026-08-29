using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record LayoutSpec
{
    private LayoutSpec(
        LayoutPrimitive primitive, GridSpec? grid, CarouselSpec? carousel,
        Scene3DSpec? scene, StickySpec? sticky, IReadOnlyList<ResponsiveOverride> responsive)
    {
        Primitive = primitive;
        Grid = grid;
        Carousel = carousel;
        Scene = scene;
        Sticky = sticky;
        Responsive = responsive;
    }

    public LayoutPrimitive Primitive { get; }
    public GridSpec? Grid { get; }
    public CarouselSpec? Carousel { get; }
    public Scene3DSpec? Scene { get; }
    public StickySpec? Sticky { get; }
    public IReadOnlyList<ResponsiveOverride> Responsive { get; }

    public static Result<LayoutSpec> Create(
        LayoutPrimitive primitive,
        GridSpec? grid = null, CarouselSpec? carousel = null,
        Scene3DSpec? scene = null, StickySpec? sticky = null,
        IReadOnlyList<ResponsiveOverride>? responsive = null)
    {
        var needsGrid = primitive is LayoutPrimitive.Grid or LayoutPrimitive.Masonry;
        var needsCarousel = primitive is LayoutPrimitive.Carousel;
        var needsScene = primitive is LayoutPrimitive.Scene3D;
        var needsSticky = primitive is LayoutPrimitive.Sticky;

        if (needsGrid && grid is null || needsCarousel && carousel is null ||
            needsScene && scene is null || needsSticky && sticky is null)
            return Result<LayoutSpec>.Fail(new Error("layout.spec_missing",
                $"Primitive {primitive} requires its matching spec."));

        if (!needsGrid && grid is not null || !needsCarousel && carousel is not null ||
            !needsScene && scene is not null || !needsSticky && sticky is not null)
            return Result<LayoutSpec>.Fail(new Error("layout.spec_orphan",
                $"Primitive {primitive} received a spec that does not belong to it."));

        var overrides = responsive ?? Array.Empty<ResponsiveOverride>();

        if (overrides.Select(o => o.Breakpoint).Distinct().Count() != overrides.Count)
            return Result<LayoutSpec>.Fail(new Error("layout.responsive_duplicate",
                "Each breakpoint may be overridden only once."));

        if (overrides.Any(o => o.Layout.Responsive.Count > 0))
            return Result<LayoutSpec>.Fail(new Error("layout.responsive_nested",
                "Responsive overrides cannot declare their own responsive overrides."));

        return Result<LayoutSpec>.Ok(new LayoutSpec(primitive, grid, carousel, scene, sticky, overrides.ToList()));
    }
}
