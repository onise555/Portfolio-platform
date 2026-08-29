namespace Folio.Infrastructure.Outbox;

public sealed class OutboxOptions
{
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(10);
    public int BatchSize { get; set; } = 20;
    public int MaxAttempts { get; set; } = 5;
    public bool Enabled { get; set; } = true;
}
