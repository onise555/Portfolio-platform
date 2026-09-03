using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Publishing;

public sealed class ScheduledPublishingOptions
{
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(1);
    public int BatchSize { get; set; } = 20;
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Publishes work that asked to publish itself.
///
/// <para>BUILD-PLAN L3. A minute's resolution rather than a second's, because the thing being
/// scheduled is "Monday morning", not a launch window - and a tighter loop would cost a query a
/// second forever to serve a feature used a handful of times a month.</para>
///
/// <para>It publishes through <see cref="WorkItem.Publish"/> like any other caller, which is the
/// whole design. A scheduled item still needs a cover, a block and a facet; if it does not have
/// them the publish is refused at the moment it comes due, the schedule is cleared so it does not
/// retry forever, and the refusal is logged with the code that explains it. The alternative -
/// a private path that skipped the invariants - would put incomplete work on the public web at
/// the one moment nobody is watching.</para>
///
/// <para>Modelled on <c>OutboxDispatcher</c>, including the single-flight gate: two instances of
/// this in one process would each load the same due rows and each try to publish them.</para>
/// </summary>
public sealed class ScheduledPublisher : BackgroundService
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<ScheduledPublishingOptions> _options;
    private readonly ILogger<ScheduledPublisher> _logger;

    public ScheduledPublisher(
        IServiceScopeFactory scopeFactory,
        IOptions<ScheduledPublishingOptions> options,
        ILogger<ScheduledPublisher> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Value.Enabled)
        {
            _logger.LogInformation("Scheduled publishing is switched off.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishWhatIsDue(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Logged and swallowed: a failed pass must not take the loop down with it, or one
                // bad row stops every future publication.
                _logger.LogError(ex, "A scheduled publishing pass failed.");
            }

            try
            {
                await Task.Delay(_options.Value.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task PublishWhatIsDue(CancellationToken ct)
    {
        if (!await OneAtATime.WaitAsync(TimeSpan.Zero, ct)) return;

        try
        {
            using var scope = _scopeFactory.CreateScope();

            var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
            var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

            var now = clock.UtcNow;

            var due = await db.WorkItems
                .Where(w => w.ScheduledPublishAt != null && w.ScheduledPublishAt <= now)
                .OrderBy(w => w.ScheduledPublishAt)
                .Take(_options.Value.BatchSize)
                .ToListAsync(ct);

            if (due.Count == 0) return;

            foreach (var item in due)
            {
                var published = item.Publish(clock);

                if (published.IsFailure)
                {
                    // Cleared rather than left to retry. The reasons a publish is refused - no
                    // cover, no block, no facet - are not the kind that fix themselves, so retrying
                    // every minute would log the same refusal forever and never publish.
                    item.CancelScheduledPublish();

                    _logger.LogWarning(
                        "Scheduled publication of {WorkItem} was refused: {Code}. The schedule has been cleared.",
                        item.Id.Value, published.Error.Code);
                }
                else
                {
                    _logger.LogInformation("Published {WorkItem} on schedule.", item.Id.Value);
                }
            }

            await db.SaveChangesAsync(ct);
        }
        finally
        {
            OneAtATime.Release();
        }
    }
}
