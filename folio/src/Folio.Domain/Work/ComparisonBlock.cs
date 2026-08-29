using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed record ComparisonBlock : ContentBlock
{
    public MediaId Before { get; }
    public MediaId After { get; }
    public ComparisonMode Mode { get; }

    private ComparisonBlock(BlockId id, int order, BlockStyle style, MediaId before, MediaId after, ComparisonMode mode)
        : base(id, order, style)
    {
        Before = before;
        After = after;
        Mode = mode;
    }

    public static Result<ComparisonBlock> Create(int order, MediaId before, MediaId after, ComparisonMode mode, BlockStyle? style = null, BlockId? id = null)
    {
        if (order < 0) return Result<ComparisonBlock>.Fail(BlockErrors.Order);
        if (before == after)
            return Result<ComparisonBlock>.Fail(new Error("block.same_media", "Before and after must differ."));
        return Result<ComparisonBlock>.Ok(new ComparisonBlock(id ?? BlockId.New(), order, style ?? BlockStyle.Default, before, after, mode));
    }
}
