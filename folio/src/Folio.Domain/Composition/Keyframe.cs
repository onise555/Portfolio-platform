using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record Keyframe
{
    private Keyframe(decimal atProgress, decimal value, Easing? easing)
    {
        AtProgress = atProgress;
        Value = value;
        Easing = easing;
    }

    public decimal AtProgress { get; }
    public decimal Value { get; }
    public Easing? Easing { get; }

    public static Result<Keyframe> Create(decimal atProgress, decimal value, Easing? easing = null)
    {
        if (atProgress is < 0m or > 1m)
            return Result<Keyframe>.Fail(new Error("keyframe.progress_range", "Keyframe progress must be within [0,1]."));
        return Result<Keyframe>.Ok(new Keyframe(atProgress, value, easing));
    }
}
