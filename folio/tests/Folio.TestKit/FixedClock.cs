using Folio.Domain.Common;

namespace Folio.TestKit;

public sealed class FixedClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 7, 26, 12, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan by) => UtcNow += by;
}
