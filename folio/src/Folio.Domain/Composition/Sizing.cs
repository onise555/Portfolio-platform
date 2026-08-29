using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public readonly record struct Sizing
{
    private Sizing(int minPx, int maxPx)
    {
        MinPx = minPx;
        MaxPx = maxPx;
    }

    public int MinPx { get; }
    public int MaxPx { get; }

    public static Result<Sizing> Create(int minPx, int maxPx)
    {
        if (minPx < 40 || maxPx > 1200 || minPx > maxPx)
            return Result<Sizing>.Fail(new Error("sizing.range", "Sizing must satisfy 40 <= min <= max <= 1200."));
        return Result<Sizing>.Ok(new Sizing(minPx, maxPx));
    }
}
