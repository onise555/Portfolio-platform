using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record MediaBlock : ContentBlock
{
    public MediaId Media { get; }
    public MediaLayout Layout { get; }
    public string? Caption { get; }

    private MediaBlock(BlockId id, int order, BlockStyle style, MediaId media, MediaLayout layout, string? caption)
        : base(id, order, style)
    {
        Media = media;
        Layout = layout;
        Caption = caption;
    }

    public static Result<MediaBlock> Create(int order, MediaId media, MediaLayout layout, string? caption = null, BlockStyle? style = null, BlockId? id = null)
    {
        if (order < 0) return Result<MediaBlock>.Fail(BlockErrors.Order);
        if (caption is { Length: > 300 })
            return Result<MediaBlock>.Fail(new Error("block.caption_long", "Caption exceeds 300 characters."));
        return Result<MediaBlock>.Ok(new MediaBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default, media, layout, caption));
    }
}
