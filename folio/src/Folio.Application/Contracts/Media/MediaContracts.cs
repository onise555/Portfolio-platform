namespace Folio.Application.Contracts;

public sealed record MediaVariantDto(string Format, int Width, string StorageKey, long Bytes);

/// <summary>
/// Everything a renderer needs to place one image well. The focal point and the placeholder are
/// not decoration: without the first, a portrait is centre-cropped and loses its subject in the
/// og:image; without the second, the page reflows when the bytes arrive.
/// </summary>
public sealed record MediaAssetDto(
    Guid Id, string Kind, string StorageKey, string? AltText, int? Width, int? Height,
    decimal? FocalX, decimal? FocalY, int? DurationMs, string? Placeholder,
    long? Bytes, string? ContentType, IReadOnlyList<MediaVariantDto> Variants,

    /// <summary>
    /// Processing, Ready or Failed - and when Failed, why. The owner's library is the one place
    /// this is shown: a visitor is served the original either way, and a page that said
    /// "processing" under a picture that renders fine would be describing the server, not the
    /// image.
    /// </summary>
    string Status, string? StatusReason,

    /// <summary>
    /// The filing the library-details route writes - what the owner calls it, what it arrived
    /// as, its digest, its licence and the attribution the licence asks for. The route replaces
    /// all five at once, and they were never read back: an editor could not show what was stored,
    /// so saving one of them blanked the other four.
    /// </summary>
    string? Title = null, string? OriginalFileName = null, string? Checksum = null,
    string? License = null, string? Attribution = null,

    /// <summary>
    /// How many places point at it - covers, blocks, facets, logos, a page's social image - which
    /// is the number a delete is refused with. Counted on the single read only; a list leaves it
    /// null rather than walk every reference once per row.
    /// </summary>
    int? Usages = null);
