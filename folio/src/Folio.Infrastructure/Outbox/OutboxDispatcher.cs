using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Outbox;

/// <summary>
/// Polls pending outbox rows in sequence order and hands each to every handler registered
/// for its event type. Delivery is at-least-once — a row is marked processed only after its
/// handlers succeed — so handlers must be idempotent. A row with no handler is completed
/// immediately: the outbox records history, it is not a dead-letter queue.
/// </summary>
public sealed class OutboxDispatcher : BackgroundService
{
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
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
        var handlers = scope.ServiceProvider.GetServices<IOutboxMessageHandler>().ToList();

        var pending = await db.Outbox
            .Where(m => m.ProcessedAt == null && m.Attempts < options.MaxAttempts)
            .OrderBy(m => m.Sequence)
            .Take(options.BatchSize)
            .ToListAsync(ct);

        if (pending.Count == 0) return;

        var now = DateTimeOffset.UtcNow;

        foreach (var message in pending)
        {
            var matching = handlers.Where(h => h.EventType == message.Type).ToList();

            try
            {
                foreach (var handler in matching)
                    await handler.Handle(message, ct);

                message.ProcessedAt = now;
                message.LastError = null;

                _logger.LogInformation(
                    "Outbox {EventType} {MessageId} dispatched to {HandlerCount} handler(s).",
                    message.Type, message.MessageId, matching.Count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;

                _logger.LogWarning(ex,
                    "Outbox {EventType} {MessageId} failed on attempt {Attempt} of {MaxAttempts}.",
                    message.Type, message.MessageId, message.Attempts, options.MaxAttempts);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
