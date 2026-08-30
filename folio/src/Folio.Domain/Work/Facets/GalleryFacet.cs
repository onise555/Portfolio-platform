using Folio.Domain.Common;
using Folio.Domain.Composition;

namespace Folio.Domain.Work.Facets;

/// <summary>
/// One image in a gallery: where it sits in the sequence, which asset it is, and an optional line
/// of editorial text.
///
/// <para>A caption is not alt text. Alt text describes the image for a reader who cannot see it
/// and is required on the media asset itself; a caption is editorial, it says what the reader is
/// looking at or why it earned its place, and most images never need one. Copying the alt text
/// into the caption is the obvious wrong guess: it makes the page say the same sentence twice to
/// anyone using a screen reader, and it leaves the gallery describing itself instead of the
/// work.</para>
/// </summary>
public sealed record GalleryItem
{
    public const int MaxCaption = 200;

    private GalleryItem(int order, MediaId media, string? caption)
    {
        Order = order;
        Media = media;
        Caption = caption;
    }

    public int Order { get; }
    public MediaId Media { get; }
    public string? Caption { get; }

    public static Result<GalleryItem> Create(int order, MediaId media, string? caption = null)
    {
        if (order < 0)
            return Result<GalleryItem>.Fail(new Error("gallery_item.order",
                "Gallery item order cannot be negative."));
        if (caption is not null && caption.Trim().Length > MaxCaption)
            return Result<GalleryItem>.Fail(new Error("gallery_item.caption",
                $"Caption is at most {MaxCaption} chars."));

        return Result<GalleryItem>.Ok(new GalleryItem(
            order, media,
            string.IsNullOrWhiteSpace(caption) ? null : caption.Trim()));
    }
}

/// <summary>
/// An ordered set of images, for work whose content is what it looks like: a photo series, an
/// illustration set, a set of screens.
///
/// <para>Sequence is part of the work rather than a rendering detail, so
/// <see cref="GalleryItem.Order"/> must run contiguously from zero instead of being inferred from
/// whatever sequence a caller happened to pass. A gap means an image was lost somewhere upstream,
/// and quietly renumbering the rest would hide the loss behind a gallery that still looks
/// complete.</para>
///
/// <para>The same image twice in one gallery is a mistake, not a design, so
/// <see cref="GalleryItem.Media"/> is unique across the set. Wanting a repeat is usually a sign
/// that this is really two galleries.</para>
/// </summary>
public sealed record GalleryFacet : WorkFacet
{
    public const int MaxItems = 60;

    private GalleryFacet(IReadOnlyList<GalleryItem> items, LayoutPrimitive? layout)
    {
        Items = items;
        Layout = layout;
    }

    public override FacetKind Kind => FacetKind.Gallery;

    public IReadOnlyList<GalleryItem> Items { get; }

    /// <summary>
    /// How the set is arranged. <see cref="LayoutPrimitive"/> carries nine values but only three
    /// of them describe a gallery: Grid, Masonry and Carousel. Stack, Split, Scene3D, Marquee,
    /// Orbit and Sticky are primitives for composing a page and say nothing about a set of
    /// images, so passing one is rejected rather than silently rendered as a grid. A silent
    /// fallback would leave a portfolio laid out in a way its owner never chose and had no way of
    /// seeing was wrong.
    /// </summary>
    public LayoutPrimitive? Layout { get; }

    public static Result<GalleryFacet> Create(
        IReadOnlyList<GalleryItem> items,
        LayoutPrimitive? layout = null)
    {
        if (items.Count == 0)
            return Fail(new Error("facet.items", "A gallery needs at least one image."));
        if (items.Count > MaxItems)
            return Fail(new Error("facet.items", $"At most {MaxItems} images."));

        var ordered = items.OrderBy(i => i.Order).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].Order != i)
                return Fail(new Error("facet.items_order",
                    "Gallery item orders must be contiguous starting at 0."));
        }

        if (ordered.Select(i => i.Media).Distinct().Count() != ordered.Count)
            return Fail(new Error("facet.items_duplicate", "Each image may appear once."));

        // Only three of the nine layout primitives mean anything for a set of images. The other
        // six describe page composition, and accepting one here would render as a grid the owner
        // never asked for.
        if (layout is not null and not (LayoutPrimitive.Grid or LayoutPrimitive.Masonry
                or LayoutPrimitive.Carousel))
            return Fail(new Error("facet.gallery_layout",
                "A gallery layout must be Grid, Masonry or Carousel."));

        return Result<GalleryFacet>.Ok(new GalleryFacet(ordered, layout));
    }

    private static Result<GalleryFacet> Fail(Error error) => Result<GalleryFacet>.Fail(error);
}
