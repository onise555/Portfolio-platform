using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record ScrollBinding
{
    private ScrollBinding(decimal startOffset, decimal endOffset, bool scrub, bool pin, bool snap)
    {
        StartOffset = startOffset;
        EndOffset = endOffset;
        Scrub = scrub;
        Pin = pin;
        Snap = snap;
    }

    public decimal StartOffset { get; }
    public decimal EndOffset { get; }
    public bool Scrub { get; }
    public bool Pin { get; }
    public bool Snap { get; }

    public static Result<ScrollBinding> Create(decimal startOffset, decimal endOffset, bool scrub, bool pin, bool snap)
    {
        if (startOffset is < 0m or > 1m || endOffset is < 0m or > 1m || startOffset >= endOffset)
            return Result<ScrollBinding>.Fail(new Error("scroll.offsets",
                "Scroll offsets must be within [0,1] with start < end."));
        if (scrub && snap)
            return Result<ScrollBinding>.Fail(new Error("scroll.scrub_snap", "Scrub and snap are mutually exclusive."));
        return Result<ScrollBinding>.Ok(new ScrollBinding(startOffset, endOffset, scrub, pin, snap));
    }
}
