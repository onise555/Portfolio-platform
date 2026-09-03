using Folio.Domain.Common;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Idempotency;

public sealed class IdempotencyOptions
{
    /// <summary>
    /// How long a remembered answer stays available to replay. Long enough to cover a client
    /// retrying through an outage, short enough that the table does not become an archive of
    /// every write the system has ever accepted.
    /// </summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Rarely, because the work is a single delete over an indexed column and nothing waits on
    /// it. Also on start, so a process that has been down over a weekend does not need a day.
    /// </summary>
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// How long a delivered outbox row is kept. Much longer than <see cref="Retention"/>, and for
    /// a different reason: an idempotency record exists so a retry can be answered, and is useless
    /// once nobody will retry. A delivered outbox row is the record that an event happened and was
    /// dispatched - the thing you read when somebody asks why a notification arrived, or did not.
    /// Thirty days is long enough to answer that and short enough that the table is not a permanent
    /// archive of every domain event the system has ever raised.
    /// </summary>
    public TimeSpan OutboxRetention { get; set; } = TimeSpan.FromDays(30);

    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Deletes remembered answers, inbox records and expired conversations.
///
/// <para>The first two tables are write-once and read-by-key, so nothing depends on an old row
/// still being there - only on it being there long enough. Without this they grow for as long as
/// the system runs, which is the kind of defect that is invisible until a disk fills.</para>
///
/// <para>Conversations are different in kind: they are swept because a visitor transcript that
/// outlives its session is a privacy rule that stopped being true. That is why they go by the
/// aggregate's own <c>ExpiresAt</c> rather than by this job's retention window.</para>
/// </summary>
public sealed class IdempotencySweeper : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<IdempotencyOptions> _options;
    private readonly ILogger<IdempotencySweeper> _logger;

    public IdempotencySweeper(
        IServiceScopeFactory scopeFactory,
        IOptions<IdempotencyOptions> options,
        ILogger<IdempotencySweeper> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = _options.Value;

        if (!options.Enabled)
        {
            _logger.LogInformation("Idempotency sweeper is disabled; records will not be removed.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Sweep(options, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Idempotency sweep failed; retrying after the sweep interval.");
            }

            try
            {
                await Task.Delay(options.SweepInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    internal async Task<(int Records, int Processed, int Conversations, int Delivered)> Sweep(
        IdempotencyOptions options, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        var cutoff = clock.UtcNow - options.Retention;

        var records = await db.IdempotencyRecords
            .Where(r => r.CreatedAt < cutoff)
            .ExecuteDeleteAsync(ct);

        // Swept on the same schedule and for the same reason. An inbox row older than the
        // retention window can only matter to a message the outbox gave up on long ago.
        var processed = await db.ProcessedMessages
            .Where(p => p.ProcessedAt < cutoff)
            .ExecuteDeleteAsync(ct);

        // Conversations go by their own expiry, not the retention window: the aggregate already
        // decided how long a session may live, and SPEC 16.2's "only within the session" is only
        // true if the transcript actually stops existing. Deleting rather than blanking, because
        // an expired visitor transcript is not something the system is entitled to keep.
        // <= and not <, matching Conversation.IsExpired exactly. A sweeper that disagreed with
        // the aggregate about what "expired" means would leave behind precisely the transcripts
        // the aggregate had already stopped serving - visible to nobody, and still on disk.
        var now = clock.UtcNow;
        var conversations = await db.Conversations
            .Where(c => c.ExpiresAt <= now)
            .ExecuteDeleteAsync(ct);

        // Delivered outbox rows, and only those. A pending row is work not yet done; a parked one
        // is the alarm - the whole point of parking is that somebody looks at it, and a sweeper
        // that tidied parked rows away would delete the evidence of the failure it is reporting.
        // The condition is written to say both out loud rather than relying on the fact that a
        // processed row cannot also be parked.
        var outboxCutoff = now - options.OutboxRetention;
        var delivered = await db.Outbox
            .Where(m => m.ProcessedAt != null && m.ProcessedAt < outboxCutoff && m.ParkedAt == null)
            .ExecuteDeleteAsync(ct);

        if (records + processed + conversations + delivered > 0)
            _logger.LogInformation(
                "Swept {Records} idempotency record(s), {Processed} inbox record(s) older than {Cutoff}, "
                + "{Conversations} expired conversation(s), and {Delivered} delivered outbox row(s) "
                + "older than {OutboxCutoff}.",
                records, processed, cutoff, conversations, delivered, outboxCutoff);

        return (records, processed, conversations, delivered);
    }
}
