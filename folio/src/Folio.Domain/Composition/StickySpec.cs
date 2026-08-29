using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record StickySpec
{
    private StickySpec(int topOffsetPx) => TopOffsetPx = topOffsetPx;

    public int TopOffsetPx { get; }

    public static Result<StickySpec> Create(int topOffsetPx)
    {
        if (topOffsetPx is < 0 or > 400)
            return Result<StickySpec>.Fail(new Error("sticky.offset", "Sticky offset must be 0..400 px."));
        return Result<StickySpec>.Ok(new StickySpec(topOffsetPx));
    }
}
