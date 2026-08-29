using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public readonly record struct Delay
{
    public const int MaxMs = 10_000;

    private Delay(int milliseconds) => Milliseconds = milliseconds;

    public int Milliseconds { get; }

    public static readonly Delay None = new(0);

    public static Result<Delay> Create(int milliseconds)
    {
        if (milliseconds is < 0 or > MaxMs)
            return Result<Delay>.Fail(new Error("delay.out_of_range", $"Delay must be between 0 and {MaxMs} ms."));
        return Result<Delay>.Ok(new Delay(milliseconds));
    }
}
