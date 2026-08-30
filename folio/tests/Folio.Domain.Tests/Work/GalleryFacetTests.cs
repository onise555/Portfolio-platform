using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class GalleryFacetTests
{
    public static void Run()
    {
        Check.Section("Facets / gallery");
        GalleryItemRules();
        GalleryFacetRules();
        LayoutRules();
        FullyPopulated();
    }

    private static void GalleryItemRules()
    {
        Check.Fails(GalleryItem.Create(-1, MediaId.New()),
            "gallery_item.order", "a negative gallery item order rejected");
        Check.Fails(GalleryItem.Create(0, MediaId.New(), new string('c', 201)),
            "gallery_item.caption", "an over-long caption rejected");
        Check.Ok(GalleryItem.Create(0, MediaId.New(), new string('c', 200)),
            "a caption at the limit accepted");
        Check.Ok(GalleryItem.Create(0, MediaId.New()),
            "an image with no caption accepted");

        // A caption is editorial and optional. Whitespace is not a caption.
        Check.True(GalleryItem.Create(0, MediaId.New(), "   ").Value.Caption is null,
            "a whitespace caption is stored as no caption");
        var trimmed = GalleryItem.Create(0, MediaId.New(), "  Contact sheet  ").Value;
        Check.True(trimmed.Caption == "Contact sheet", "a caption is trimmed");
    }

    private static void GalleryFacetRules()
    {
        Check.Fails(GalleryFacet.Create(Array.Empty<GalleryItem>()),
            "facet.items", "a gallery with no images rejected");
        Check.Fails(GalleryFacet.Create(Enumerable.Range(0, 61).Select(Item).ToList()),
            "facet.items", "more than sixty images rejected");
        Check.Ok(GalleryFacet.Create(Enumerable.Range(0, 60).Select(Item).ToList()),
            "sixty images accepted");
        Check.Ok(GalleryFacet.Create(new[] { Item(0) }),
            "a gallery of one image accepted");

        // A gap means an image was dropped upstream, and renumbering would hide the loss.
        Check.Fails(GalleryFacet.Create(new[] { Item(0), Item(2) }),
            "facet.items_order", "a gap in gallery item order rejected");
        Check.Fails(GalleryFacet.Create(new[] { Item(1), Item(2) }),
            "facet.items_order", "a gallery that does not start at zero rejected");
        Check.Fails(GalleryFacet.Create(new[] { Item(0), Item(0) }),
            "facet.items_order", "two images claiming the same position rejected");

        // The same image twice in one gallery is a mistake, not a design.
        var media = MediaId.New();
        Check.Fails(GalleryFacet.Create(new[]
            {
                GalleryItem.Create(0, media).Value,
                GalleryItem.Create(1, media).Value
            }),
            "facet.items_duplicate", "the same image twice in one gallery rejected");
    }

    private static void LayoutRules()
    {
        // Only three of the nine primitives describe a set of images.
        Check.Ok(GalleryFacet.Create(new[] { Item(0) }, LayoutPrimitive.Grid),
            "a grid layout accepted");
        Check.Ok(GalleryFacet.Create(new[] { Item(0) }, LayoutPrimitive.Masonry),
            "a masonry layout accepted");
        Check.Ok(GalleryFacet.Create(new[] { Item(0) }, LayoutPrimitive.Carousel),
            "a carousel layout accepted");
        Check.Ok(GalleryFacet.Create(new[] { Item(0) }),
            "a gallery with no stated layout accepted");

        // The other six compose a page. Rejected rather than quietly rendered as a grid.
        Check.Fails(GalleryFacet.Create(new[] { Item(0) }, LayoutPrimitive.Stack),
            "facet.gallery_layout", "a stack layout rejected for a gallery");
        Check.Fails(GalleryFacet.Create(new[] { Item(0) }, LayoutPrimitive.Split),
            "facet.gallery_layout", "a split layout rejected for a gallery");
        Check.Fails(GalleryFacet.Create(new[] { Item(0) }, LayoutPrimitive.Scene3D),
            "facet.gallery_layout", "a 3D scene layout rejected for a gallery");
        Check.Fails(GalleryFacet.Create(new[] { Item(0) }, LayoutPrimitive.Marquee),
            "facet.gallery_layout", "a marquee layout rejected for a gallery");
        Check.Fails(GalleryFacet.Create(new[] { Item(0) }, LayoutPrimitive.Orbit),
            "facet.gallery_layout", "an orbit layout rejected for a gallery");
        Check.Fails(GalleryFacet.Create(new[] { Item(0) }, LayoutPrimitive.Sticky),
            "facet.gallery_layout", "a sticky layout rejected for a gallery");
    }

    private static void FullyPopulated()
    {
        var first = MediaId.New();
        var second = MediaId.New();

        var facet = GalleryFacet.Create(new[]
            {
                GalleryItem.Create(1, second, "  Detail of the second panel  ").Value,
                GalleryItem.Create(0, first).Value
            },
            LayoutPrimitive.Masonry);

        Check.Ok(facet, "a fully described gallery facet accepted");
        Check.True(facet.Value.Kind == FacetKind.Gallery, "a gallery facet reports its kind");
        Check.True(facet.Value.Items.Count == 2, "both images survive Create");
        Check.True(facet.Value.Items[0].Media == first,
            "images are stored in order, not in the order they were passed");
        Check.True(facet.Value.Items[1].Caption == "Detail of the second panel",
            "a caption survives Create trimmed");
        Check.True(facet.Value.Items[0].Caption is null, "an uncaptioned image keeps no caption");
        Check.True(facet.Value.Layout == LayoutPrimitive.Masonry,
            "the chosen layout survives Create");
    }

    private static GalleryItem Item(int order) => GalleryItem.Create(order, MediaId.New()).Value;
}
