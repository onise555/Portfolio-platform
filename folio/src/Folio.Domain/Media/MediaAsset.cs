using Folio.Domain.Common;

namespace Folio.Domain.Media;

public sealed class MediaAsset : AggregateRoot<MediaId>
{
#pragma warning disable CS8618 // EF Core materialization
    private MediaAsset() { }
#pragma warning restore CS8618

    private MediaAsset(
        MediaId id, UserId ownerId, MediaKind kind, string storageKey, string? altText, int? width, int? height)
        : base(id)
    {
        OwnerId = ownerId;
        Kind = kind;
        StorageKey = storageKey;
        AltText = altText;
        Width = width;
        Height = height;
    }

    /// <summary>
    /// Whose library this belongs to. Without it, listing the media library would hand every
    /// account every other account's uploads — including the covers of unpublished drafts.
    /// </summary>
    public UserId OwnerId { get; private set; }

    public MediaKind Kind { get; private set; }
    public string StorageKey { get; private set; }
    public string? AltText { get; private set; }
    public int? Width { get; private set; }
    public int? Height { get; private set; }

    public static Result<MediaAsset> Create(
        UserId ownerId, MediaKind kind, string storageKey,
        string? altText = null, int? width = null, int? height = null)
    {
        if (string.IsNullOrWhiteSpace(storageKey) || storageKey.Trim().Length > 500)
            return Result<MediaAsset>.Fail(new Error("media.storage_key", "Storage key is required (max 500 chars)."));

        if (kind == MediaKind.Image && string.IsNullOrWhiteSpace(altText))
            return Result<MediaAsset>.Fail(new Error("media.alt_required",
                "Images cannot exist without alt text — accessibility is an invariant here."));

        if (altText is { Length: > 300 })
            return Result<MediaAsset>.Fail(new Error("media.alt_long", "Alt text exceeds 300 characters."));

        if (width.HasValue != height.HasValue
            || (width is { } w && w <= 0)
            || (height is { } h && h <= 0))
            return Result<MediaAsset>.Fail(new Error("media.dimensions",
                "Width and height must be provided together and be positive."));

        return Result<MediaAsset>.Ok(new MediaAsset(
            MediaId.New(), ownerId, kind, storageKey.Trim(), altText?.Trim(), width, height));
    }

    public Result UpdateDimensions(int? width, int? height)
    {
        if (width.HasValue != height.HasValue
            || (width is { } w && w <= 0)
            || (height is { } h && h <= 0))
            return Result.Fail(new Error("media.dimensions",
                "Width and height must be provided together and be positive."));

        Width = width;
        Height = height;
        return Result.Ok();
    }

    public Result UpdateAltText(string? altText)
    {
        if (Kind == MediaKind.Image && string.IsNullOrWhiteSpace(altText))
            return Result.Fail(new Error("media.alt_required", "Images cannot lose their alt text."));
        if (altText is { Length: > 300 })
            return Result.Fail(new Error("media.alt_long", "Alt text exceeds 300 characters."));
        AltText = altText?.Trim();
        return Result.Ok();
    }
}
