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
                await DispatchBatch(options, stoppingToken);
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

    private async Task DispatchBatch(OutboxOptions options, CancellationToken ct)
    {
        // One dispatch at a time, whatever starts it. Two overlapping runs would read the same
        // pending rows and deliver each of them twice.
        if (!await OneAtATime.WaitAsync(TimeSpan.Zero, ct))
        {
            _logger.LogDebug("Outbox batch skipped: another dispatch is already running.");
            return;
        }

        try
        {
            await Dispatch(options, ct);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    internal async Task Dispatch(OutboxOptions options, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
        var handlers = scope.ServiceProvider.GetServices<IOutboxMessageHandler>().ToList();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        var now = clock.UtcNow;

        var pending = await db.Outbox
            .Where(m => m.ProcessedAt == null && m.ParkedAt == null
                        && (m.NextAttemptAt == null || m.NextAttemptAt <= now))
            .OrderBy(m => m.Sequence)
            .Take(options.BatchSize)
            .ToListAsync(ct);

        if (pending.Count == 0) return;

        foreach (var message in pending)
        {
            var matching = handlers.Where(h => h.EventType == message.Type).ToList();

            try
            {
                foreach (var handler in matching)
                    await handler.Handle(message, ct);

                message.ProcessedAt = now;
                message.LastError = null;
                message.NextAttemptAt = null;

                _logger.LogInformation(
                    "Outbox {EventType} {MessageId} dispatched to {HandlerCount} handler(s).",
                    message.Type, message.MessageId, matching.Count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;

                if (message.Attempts >= options.MaxAttempts)
                {
                    message.ParkedAt = now;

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

                    _logger.LogWarning(ex,
                        "Outbox {EventType} {MessageId} failed on attempt {Attempt} of {MaxAttempts}; "
                        + "retrying after {Delay}.",
                        message.Type, message.MessageId, message.Attempts, options.MaxAttempts, delay);
                }
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
