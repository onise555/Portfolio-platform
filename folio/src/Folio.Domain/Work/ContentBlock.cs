using Folio.Domain.Common;

namespace Folio.Domain.Work;

public abstract record ContentBlock(BlockId Id, int Order, BlockStyle Style);

internal static class BlockErrors
{
    public static readonly Error Order = new("block.order", "Block order cannot be negative.");

    internal const int MaxCaption = 300;

    /// <summary>The caption rule every captioned block shares, so the five cannot drift apart.</summary>
    internal static Result Caption(string? caption) =>
        caption is { Length: > MaxCaption }
            ? Result.Fail(new Error("block.caption_long", "Caption exceeds 300 characters."))
            : Result.Ok();

    /// <summary>Blank is no caption: a caption of spaces would draw an empty line under the block.</summary>
    internal static string? Clean(string? caption) => string.IsNullOrWhiteSpace(caption) ? null : caption.Trim();
}
