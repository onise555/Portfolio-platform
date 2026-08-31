using Folio.Domain.Common;

namespace Folio.Domain.Composition;

/// <summary>
/// One cell of an asymmetric grid: which position it applies to, how far it spans, and what
/// shape it holds while it does.
///
/// <para>This is the difference between a grid and a layout. "The first card takes two columns",
/// "seven of twelve image, five text" - the whole front page of FRONTEND-DESIGN is built on
/// exactly this, and without it every grid is evenly divided, which is the single most reliable
/// signal that a portfolio was generated rather than designed.</para>
/// </summary>
public sealed record SpanRule
{
    private SpanRule(int index, int columnSpan, int rowSpan, AspectRatio? aspect)
    {
        Index = index;
        ColumnSpan = columnSpan;
        RowSpan = rowSpan;
        Aspect = aspect;
    }

    /// <summary>The position in the grid this applies to, counted from zero.</summary>
    public int Index { get; }

    public int ColumnSpan { get; }
    public int RowSpan { get; }

    /// <summary>The shape the cell holds. Null lets the content decide.</summary>
    public AspectRatio? Aspect { get; }

    public static Result<SpanRule> Create(int index, int columnSpan, int rowSpan = 1, AspectRatio? aspect = null)
    {
        if (index < 0)
            return Result<SpanRule>.Fail(new Error("span.index", "Span index cannot be negative."));
        if (columnSpan is < 1 or > 12)
            return Result<SpanRule>.Fail(new Error("span.columns", "A span covers between 1 and 12 columns."));
        if (rowSpan is < 1 or > 6)
            return Result<SpanRule>.Fail(new Error("span.rows", "A span covers between 1 and 6 rows."));

        return Result<SpanRule>.Ok(new SpanRule(index, columnSpan, rowSpan, aspect));
    }
}

public sealed record GridSpec
{
    public const int MaxSpanRules = 24;

    private GridSpec(int columns, int gapPx, bool autoFit, bool flowDense, IReadOnlyList<SpanRule> spanRules)
    {
        Columns = columns;
        GapPx = gapPx;
        AutoFit = autoFit;
        FlowDense = flowDense;
        SpanRules = spanRules;
    }

    public int Columns { get; }
    public int GapPx { get; }
    public bool AutoFit { get; }
    public bool FlowDense { get; }

    /// <summary>
    /// The cells that break the even division. Empty is a plain grid, which is the right default
    /// and the wrong front page.
    /// </summary>
    public IReadOnlyList<SpanRule> SpanRules { get; }

    public static Result<GridSpec> Create(
        int columns, int gapPx, bool autoFit = false, bool flowDense = false,
        IReadOnlyList<SpanRule>? spanRules = null)
    {
        if (columns is < 1 or > 12)
            return Result<GridSpec>.Fail(new Error("grid.columns", "Grid columns must be between 1 and 12."));
        if (gapPx is < 0 or > 200)
            return Result<GridSpec>.Fail(new Error("grid.gap", "Grid gap must be between 0 and 200 px."));

        var rules = spanRules ?? Array.Empty<SpanRule>();

        if (rules.Count > MaxSpanRules)
            return Result<GridSpec>.Fail(new Error("grid.span_rules",
                $"At most {MaxSpanRules} span rules."));

        // Two rules for one position is not a conflict the renderer can resolve, so it is not one
        // the renderer should meet: whichever it applied would be a coin toss the designer lost.
        if (rules.Select(r => r.Index).Distinct().Count() != rules.Count)
            return Result<GridSpec>.Fail(new Error("grid.span_duplicate",
                "Each grid position takes at most one span rule."));

        // A cell cannot be wider than the grid it sits in. Allowing it would push the row out
        // silently in every browser and differently in each.
        if (rules.Any(r => r.ColumnSpan > columns))
            return Result<GridSpec>.Fail(new Error("grid.span_overflow",
                $"A span cannot cover more than the grid's {columns} columns."));

        return Result<GridSpec>.Ok(new GridSpec(columns, gapPx, autoFit, flowDense, rules.ToList()));
    }
}
