using System.Text.RegularExpressions;

namespace Folio.Domain.Common;

public sealed record DateRange
{
    private DateRange(DateOnly start, DateOnly? end)
    {
        Start = start;
        End = end;
    }

    public DateOnly Start { get; }
    public DateOnly? End { get; }
    public bool IsOngoing => End is null;

    public static Result<DateRange> Create(DateOnly start, DateOnly? end)
    {
        if (end is not null && end.Value < start)
            return Result<DateRange>.Fail(new Error("range.end_before_start", "End date cannot precede start date."));
        return Result<DateRange>.Ok(new DateRange(start, end));
    }
}
