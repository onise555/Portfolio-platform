using Folio.Domain.Common;

namespace Folio.Domain.Presentation;

public sealed record RadiusScale
{
    private RadiusScale(IReadOnlyList<int> stepsPx) => StepsPx = stepsPx;

    public IReadOnlyList<int> StepsPx { get; }

    public static Result<RadiusScale> Create(IReadOnlyList<int> stepsPx)
    {
        if (stepsPx is not { Count: >= 3 and <= 8 })
            return Result<RadiusScale>.Fail(new Error("radius.count", "Radius scale needs 3..8 steps."));
        if (stepsPx.Any(s => s is < 0 or > 999))
            return Result<RadiusScale>.Fail(new Error("radius.range", "Radius steps must be 0..999 px."));
        for (var i = 1; i < stepsPx.Count; i++)
        {
            if (stepsPx[i] <= stepsPx[i - 1])
                return Result<RadiusScale>.Fail(new Error("radius.order", "Radius steps must strictly increase."));
        }
        return Result<RadiusScale>.Ok(new RadiusScale(stepsPx.ToList()));
    }
}
