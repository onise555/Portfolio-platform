using Folio.Domain.Common;

namespace Folio.Domain.Media;

/// <summary>
/// The encodings a variant may be stored in, best first.
///
/// <para>A closed set rather than a free string, because the value is written straight into a
/// source type attribute. A typo such as "webm" would produce a candidate no browser matches,
/// and the picture element would fall through to nothing at all rather than to the JPEG.</para>
/// </summary>
public enum MediaVariantFormat { Avif, WebP, Jpeg }

/// <summary>
/// One pre-rendered encoding of an asset at one width: the file a single srcset entry points at.
///
/// <para>The set is recorded rather than derived, because a page has to state the width and the
/// format of every candidate in its markup before any of them is fetched, and it cannot ask
/// storage at render time. Without the width a browser cannot pick, so it takes the largest
/// file; without the byte size nothing downstream can notice that a thumbnail is quietly the
/// four megabyte original under a smaller name.</para>
/// </summary>
public sealed record MediaVariant
{
    public const int MinWidth = 1;
    public const int MaxWidth = 8000;
    public const int MaxStorageKey = 500;

    private MediaVariant(MediaVariantFormat format, int width, string storageKey, long bytes)
    {
        Format = format;
        Width = width;
        StorageKey = storageKey;
        Bytes = bytes;
    }

    public MediaVariantFormat Format { get; }
    public int Width { get; }
    public string StorageKey { get; }
    public long Bytes { get; }

    public static Result<MediaVariant> Create(
        MediaVariantFormat format, int width, string storageKey, long bytes)
    {
        if (width is < MinWidth or > MaxWidth)
            return Result<MediaVariant>.Fail(new Error("variant.width",
                $"Variant width must be between {MinWidth} and {MaxWidth}."));

        if (string.IsNullOrWhiteSpace(storageKey) || storageKey.Trim().Length > MaxStorageKey)
            return Result<MediaVariant>.Fail(new Error("variant.storage_key",
                $"Variant storage key is required (max {MaxStorageKey} chars)."));

        if (bytes <= 0)
            return Result<MediaVariant>.Fail(new Error("variant.bytes",
                "A variant with no bytes is a missing file, not a small one."));

        return Result<MediaVariant>.Ok(new MediaVariant(format, width, storageKey.Trim(), bytes));
    }
}
