using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public readonly record struct Duration
{
    public const int MinMs = 16;
    public const int MaxMs = 60_000;

    private Duration(int milliseconds) => Milliseconds = milliseconds;

    public int Milliseconds { get; }

    public static Result<Duration> Create(int milliseconds)
    {
        if (milliseconds is < MinMs or > MaxMs)
            return Result<Duration>.Fail(new Error("duration.out_of_range",
                $"Duration must be between {MinMs} and {MaxMs} ms."));
        return Result<Duration>.Ok(new Duration(milliseconds));
    }
}
