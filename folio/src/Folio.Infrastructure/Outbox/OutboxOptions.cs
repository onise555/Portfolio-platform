namespace Folio.Infrastructure.Outbox;

public sealed class OutboxOptions
{
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(10);
    public int BatchSize { get; set; } = 20;
    public int MaxAttempts { get; set; } = 5;
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// The first retry delay. It doubles per attempt, so five attempts span roughly half an hour
    /// rather than fifty seconds - long enough for a downstream to restart, short enough that a
    /// transient failure is not left overnight.
    /// </summary>
    public TimeSpan RetryBackoff { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>A ceiling, so the last attempt is not a day away.</summary>
    public TimeSpan MaxRetryBackoff { get; set; } = TimeSpan.FromMinutes(30);
}
