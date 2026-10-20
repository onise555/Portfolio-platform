using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Outbox;

/// <summary>
/// Polls pending outbox rows in sequence order and hands each to every handler registered for its
/// event type. Delivery is at-least-once - a row is marked processed only after its handlers
/// succeed - so handlers must be idempotent. A row with no handler is completed immediately: the
/// outbox records history, it is not a dead-letter queue.
///
/// <para>A failure now waits before it is retried, doubling each time. Retrying on the very next
/// poll meant five attempts covered fifty seconds, which is shorter than most restarts: the
/// system gave up before the thing it was talking to had finished coming back.</para>
///
/// <para>A message that exhausts its attempts is parked with a timestamp and logged as an error,
/// rather than simply falling out of the pending filter. A row that disappears from every query
/// is a delivery nobody will ever know failed.</para>
///
/// <para>Only one dispatch runs at a time. There is one instance today, but a second - a restart
/// overlapping a shutdown, a scaled deployment later - would have both reading the same pending
/// rows and delivering each twice, which is two emails rather than one.</para>
///
/// <para>A full batch means more are waiting, and the next one is taken at once rather than after
/// the poll interval. One batch a poll held a burst - an owner saving a layout part by part raises
/// an event per part - in front of everything behind it: seven hundred cache evictions at twenty a
/// poll kept a password reset waiting for over ten minutes.</para>
/// </summary>
public sealed class OutboxDispatcher : BackgroundService
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<OutboxOptions> _options;
    private readonly ILogger<OutboxDispatcher> _logger;

    public OutboxDispatcher(
        IServiceScopeFactory scopeFactory,
        IOptions<OutboxOptions> options,
        ILogger<OutboxDispatcher> logger)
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
            _logger.LogInformation("Outbox dispatcher disabled by configuration.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Drain(options, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Outbox batch failed; retrying after the poll interval.");
            }

            try
            {
                await Task.Delay(options.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>The most batches taken back to back before the poll interval is waited again.</summary>
    internal const int MaxBatchesInARow = 50;

    /// <summary>
    /// Batch after batch while each comes back full - the queue is longer than a batch - up to
    /// <see cref="MaxBatchesInARow"/>, so a handler that keeps a message eligible cannot spin the
    /// loop. Returns how many messages were claimed in all.
    /// </summary>
    internal async Task<int> Drain(OutboxOptions options, CancellationToken ct)
    {
        var total = 0;
        for (var i = 0; i < MaxBatchesInARow && !ct.IsCancellationRequested; i++)
        {
            var claimed = await DispatchBatch(options, ct);
            total += claimed;
            if (claimed < options.BatchSize) break;
        }
        return total;
    }

    private async Task<int> DispatchBatch(OutboxOptions options, CancellationToken ct)
    {
        // One dispatch at a time, whatever starts it. Two overlapping runs would read the same
        // pending rows and deliver each of them twice.
        if (!await OneAtATime.WaitAsync(TimeSpan.Zero, ct))
        {
            _logger.LogDebug("Outbox batch skipped: another dispatch is already running.");
            return 0;
        }

        try
        {
            return await Dispatch(options, ct);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>
    /// Hands a message back. Called on every terminal outcome - delivered, parked, or scheduled
    /// for another attempt - because a claim describes who is working on a row now, and after any
    /// of those three nobody is.
    /// </summary>
    private static void Release(OutboxMessage message)
    {
        message.ClaimedBy = null;
        message.ClaimedUntil = null;
    }

    /// <summary>
    /// Clears the body of a message whose handler declared it a secret, once the message can do
    /// no more work.
    ///
    /// <para>Outbox rows are kept rather than deleted, which is what makes the outbox auditable
    /// and is right for every message except one carrying a credential. The password reset event
    /// holds a plaintext token, and <c>User</c> stores only its digest precisely so that reading
    /// the database does not let somebody mint a reset - which this table handed them anyway, and
    /// kept handing them, because nothing ever removes a row.</para>
    ///
    /// <para>The row survives: type, timestamps, attempts and the fact that it happened are the
    /// audit trail, and none of them is the secret. Only the payload goes.</para>
    /// </summary>
    private static void Redact(OutboxMessage message, IReadOnlyList<IOutboxMessageHandler> matching)
    {
        if (message.Payload.Length == 0) return;
        if (!matching.Any(h => h is IRedactAfterHandling)) return;

        message.Payload = string.Empty;
    }

    /// <summary>One batch: claimed, handled, saved. Returns how many messages it claimed.</summary>
    internal async Task<int> Dispatch(OutboxOptions options, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
        var handlers = scope.ServiceProvider.GetServices<IOutboxMessageHandler>().ToList();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        var now = clock.UtcNow;

        // Claimed before it is read, not after. The semaphore above is a promise about one
        // process; a second replica reading the same rows would deliver every one of them twice,
        // and the Inbox only catches that on the consuming side - an email already sent has
        // already been sent. A conditional UPDATE is what makes the claim atomic, on both
        // providers, without a lock hint only one of them understands: two instances issue the
        // same statement, the database serialises them, and the second one's WHERE no longer
        // matches the rows the first took.
        var lease = Guid.NewGuid().ToString("N");
        var until = now.Add(options.LeaseDuration);

        var candidates = await db.Outbox
            .Where(m => m.ProcessedAt == null && m.ParkedAt == null
                        && (m.NextAttemptAt == null || m.NextAttemptAt <= now)
                        && (m.ClaimedUntil == null || m.ClaimedUntil <= now))
            .OrderBy(m => m.Sequence)
            .Take(options.BatchSize)
            .Select(m => m.Sequence)
            .ToListAsync(ct);

        if (candidates.Count > 0)
            await db.Outbox
                .Where(m => candidates.Contains(m.Sequence)
                            && (m.ClaimedUntil == null || m.ClaimedUntil <= now))
                .ExecuteUpdateAsync(
                    set => set.SetProperty(m => m.ClaimedBy, lease)
                              .SetProperty(m => m.ClaimedUntil, until),
                    ct);

        // Only what this instance actually won. A row another replica claimed between the two
        // statements above simply is not here, which is the whole point.
        var pending = await db.Outbox
            .Where(m => m.ClaimedBy == lease)
            .OrderBy(m => m.Sequence)
            .ToListAsync(ct);

        // The lag, taken from the batch already in hand rather than by a second query. Ordered by
        // sequence, so the first row is the oldest thing still waiting - which is the number that
        // distinguishes a big queue that drains from a small one that is stuck.
        FolioMetrics.OutboxLagSeconds.Record(
            pending.Count == 0 ? 0 : Math.Max(0, (now - pending[0].OccurredAt).TotalSeconds));

        if (pending.Count == 0) return 0;

        // Which handlers have already dealt with which of these messages. Read once for the
        // whole batch rather than per handler: without it, a message whose second handler threw
        // would run its first handler again on every retry.
        var ids = pending.Select(m => m.MessageId).ToList();
        var alreadyDone = (await db.ProcessedMessages
                .Where(p => ids.Contains(p.MessageId))
                .Select(p => new { p.MessageId, p.Handler })
                .ToListAsync(ct))
            .Select(p => (p.MessageId, p.Handler))
            .ToHashSet();

        foreach (var message in pending)
        {
            var matching = handlers.Where(h => h.EventType == message.Type).ToList();

            try
            {
                foreach (var handler in matching)
                {
                    var name = handler.GetType().Name;
                    if (alreadyDone.Contains((message.MessageId, name)))
                    {
                        _logger.LogDebug(
                            "Outbox {MessageId} was already handled by {Handler}; skipping.",
                            message.MessageId, name);
                        continue;
                    }

                    await handler.Handle(message, ct);

                    // Recorded immediately, so a later handler throwing cannot undo the fact
                    // that this one succeeded. Saved with the message state below, in the one
                    // transaction that closes out this batch.
                    db.ProcessedMessages.Add(new ProcessedMessage(message.MessageId, name, now));
                }

                message.ProcessedAt = now;
                Release(message);
                message.LastError = null;
                message.NextAttemptAt = null;
                Redact(message, matching);

                _logger.LogInformation(
                    "Outbox {EventType} {MessageId} dispatched to {HandlerCount} handler(s).",
                    message.Type, message.MessageId, matching.Count);
            }
            catch (OutboxDeferredException deferred)
            {
                // Not a failure: no attempt counted, no error kept. The handlers that already ran
                // are recorded above and are skipped when the message comes round again.
                message.NextAttemptAt = deferred.Until > now ? deferred.Until : now;
                message.LastError = null;
                Release(message);

                _logger.LogInformation(
                    "Outbox {EventType} {MessageId} deferred until {Until}: {Reason}",
                    message.Type, message.MessageId, deferred.Until, deferred.Message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;

                if (message.Attempts >= options.MaxAttempts)
                {
                    message.ParkedAt = now;
                    Release(message);

                    // Parked is terminal, so this message will never be delivered - and a
                    // credential nobody is going to use must not stay readable for it.
                    Redact(message, matching);

                    // Counted as well as logged. A log line is where a parked message goes to be
                    // read by nobody; a counter is what an alert can watch, and this one should
                    // sit at zero.
                    FolioMetrics.RecordParked(message.Type);

                    // An error, not a warning: this one is finished failing and needs a person.
                    _logger.LogError(ex,
                        "Outbox {EventType} {MessageId} parked after {Attempts} attempts. "
                        + "It will not be retried until somebody releases it.",
                        message.Type, message.MessageId, message.Attempts);
                }
                else
                {
                    var delay = TimeSpan.FromTicks(options.RetryBackoff.Ticks * (1L << (message.Attempts - 1)));
                    if (delay > options.MaxRetryBackoff) delay = options.MaxRetryBackoff;

                    message.NextAttemptAt = now.Add(delay);

                    // Released, or the lease would outlast the backoff and hold the retry until
                    // it expired. The backoff is the schedule; the lease is only about who is
                    // working on it right now, and nobody is.
                    Release(message);

                    _logger.LogWarning(ex,
                        "Outbox {EventType} {MessageId} failed on attempt {Attempt} of {MaxAttempts}; "
                        + "retrying after {Delay}.",
                        message.Type, message.MessageId, message.Attempts, options.MaxAttempts, delay);
                }
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Only one thing in this batch can collide: an inbox row another instance wrote
            // between the read above and here. The semaphore rules that out within a process,
            // so this is the two-replica case.
            //
            // Losing the whole batch to it would be the worse outcome - the message state would
            // roll back and every message here would be delivered again. So the losing inbox
            // rows are dropped and the batch is saved without them.
            var duplicates = db.ChangeTracker.Entries<ProcessedMessage>()
                .Where(e => e.State == EntityState.Added)
                .ToList();

            if (duplicates.Count == 0) throw;

            _logger.LogWarning(ex,
                "Outbox batch hit a concurrent inbox write; {Count} record(s) dropped and the "
                + "batch saved without them.", duplicates.Count);

            foreach (var entry in duplicates) entry.State = EntityState.Detached;

            await db.SaveChangesAsync(ct);
        }

        return pending.Count;
    }
}
