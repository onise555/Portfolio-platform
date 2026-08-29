using Folio.Domain.Common;

namespace Folio.Domain.Presentation;

public sealed record SpacingScale
{
    private SpacingScale(IReadOnlyList<int> stepsPx) => StepsPx = stepsPx;

    public IReadOnlyList<int> StepsPx { get; }

    public static Result<SpacingScale> Create(IReadOnlyList<int> stepsPx)
    {
        if (stepsPx is not { Count: >= 4 and <= 12 })
            return Result<SpacingScale>.Fail(new Error("spacing.count", "Spacing scale needs 4..12 steps."));
        if (stepsPx.Any(s => s is < 0 or > 200))
            return Result<SpacingScale>.Fail(new Error("spacing.range", "Spacing steps must be 0..200 px."));
        for (var i = 1; i < stepsPx.Count; i++)
        {
            if (stepsPx[i] <= stepsPx[i - 1])
                return Result<SpacingScale>.Fail(new Error("spacing.order", "Spacing steps must strictly increase."));
        }
        return Result<SpacingScale>.Ok(new SpacingScale(stepsPx.ToList()));
    }
}
