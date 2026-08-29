using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record GridSpec
{
    private GridSpec(int columns, int gapPx, bool autoFit, bool flowDense)
    {
        Columns = columns;
        GapPx = gapPx;
        AutoFit = autoFit;
        FlowDense = flowDense;
    }

    public int Columns { get; }
    public int GapPx { get; }
    public bool AutoFit { get; }
    public bool FlowDense { get; }

    public static Result<GridSpec> Create(int columns, int gapPx, bool autoFit = false, bool flowDense = false)
    {
        if (columns is < 1 or > 12)
            return Result<GridSpec>.Fail(new Error("grid.columns", "Grid columns must be between 1 and 12."));
        if (gapPx is < 0 or > 200)
            return Result<GridSpec>.Fail(new Error("grid.gap", "Grid gap must be between 0 and 200 px."));
        return Result<GridSpec>.Ok(new GridSpec(columns, gapPx, autoFit, flowDense));
    }
}
