using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record ComparisonBlock : ContentBlock
{
    public MediaId Before { get; }
    public MediaId After { get; }
    public ComparisonMode Mode { get; }

    /// <summary>A line under the block, as a media block has - optional, at most 300 characters.</summary>
    public string? Caption { get; }

    private ComparisonBlock(BlockId id, int order, BlockStyle style, MediaId before, MediaId after, ComparisonMode mode,
        string? caption = null)
        : base(id, order, style)
    {
        Caption = caption;
        Before = before;
        After = after;
        Mode = mode;
    }

    public static Result<ComparisonBlock> Create(int order, MediaId before, MediaId after, ComparisonMode mode, BlockStyle? style = null, BlockId? id = null,
        string? caption = null)
    {
        if (order < 0) return Result<ComparisonBlock>.Fail(BlockErrors.Order);
        var captioned = BlockErrors.Caption(caption);
        if (captioned.IsFailure) return Result<ComparisonBlock>.Fail(captioned.Error);
        if (before == after)
            return Result<ComparisonBlock>.Fail(new Error("block.same_media", "Before and after must differ."));
        return Result<ComparisonBlock>.Ok(new ComparisonBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default, before, after, mode,
            BlockErrors.Clean(caption)));
    }
}
