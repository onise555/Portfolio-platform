using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record Easing
{
    private Easing(EasingKind kind, IReadOnlyList<decimal>? cubicBezier, SpringSpec? spring)
    {
        Kind = kind;
        CubicBezier = cubicBezier;
        Spring = spring;
    }

    public EasingKind Kind { get; }
    public IReadOnlyList<decimal>? CubicBezier { get; }
    public SpringSpec? Spring { get; }

    public static readonly Easing Linear = new(EasingKind.Linear, null, null);
    public static readonly Easing Standard = new(EasingKind.Standard, null, null);
    public static readonly Easing Emphasized = new(EasingKind.Emphasized, null, null);

    public static Result<Easing> Custom(IReadOnlyList<decimal> cubicBezier)
    {
        if (cubicBezier is not { Count: 4 })
            return Result<Easing>.Fail(new Error("easing.bezier_length", "Cubic bezier requires exactly 4 values."));
        if (cubicBezier[0] is < 0m or > 1m || cubicBezier[2] is < 0m or > 1m)
            return Result<Easing>.Fail(new Error("easing.bezier_x_range", "Bezier x1 and x2 must be within [0,1]."));
        return Result<Easing>.Ok(new Easing(EasingKind.Custom, cubicBezier.ToList(), null));
    }

    public static Result<Easing> OfSpring(SpringSpec spring) =>
        Result<Easing>.Ok(new Easing(EasingKind.Spring, null, spring));
}
