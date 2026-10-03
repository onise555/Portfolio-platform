using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Copilot;

/// <summary>
/// SPEC 16.3's first row: once a week, every published portfolio is owed its digest. The job
/// writes a <see cref="WeeklyDigestDue"/> to the outbox and nothing else; the notification
/// handler reads the numbers and the owner's routing says where it goes.
///
/// <para>Once, by construction: the message id is derived from the portfolio and the week, and
/// the outbox refuses a second row with the same id. A job that restarts, or two instances, or
/// an hourly check that fires all Monday afternoon, all write the same row once.</para>
/// </summary>
public sealed class WeeklyDigestJob : BackgroundService
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<CopilotOptions> _options;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<WeeklyDigestJob> _logger;

    public WeeklyDigestJob(IServiceScopeFactory scopeFactory, IOptions<CopilotOptions> options, IDateTimeProvider clock, ILogger<WeeklyDigestJob> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _clock = clock;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = _options.Value;
        if (!options.DigestEnabled)
        {
            _logger.LogInformation("The weekly digest is switched off.");
            return;
        }

        try { await Task.Delay(options.StartDelay, stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (await OneAtATime.WaitAsync(TimeSpan.Zero, stoppingToken))
            {
                try
                {
                    var written = await RunOnce(stoppingToken);
                    if (written > 0) _logger.LogInformation("Weekly digest due for {Count} portfolio(s).", written);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { _logger.LogError(ex, "Weekly digest pass failed; it will run again after the interval."); }
                finally { OneAtATime.Release(); }
            }

            try { await Task.Delay(options.CheckInterval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>One pass: how many digests were written. Internal so a test can run it without a Monday.</summary>
    internal async Task<int> RunOnce(CancellationToken ct)
    {
        var options = _options.Value;
        var now = _clock.UtcNow;
        if (now.DayOfWeek != options.DigestDay || now.Hour < options.DigestHourUtc) return 0;

        // The week that just ended: the digest written on Monday is about the Monday before.
        var weekStart = Folio.Application.Copilot.Digests.WeekStartOf(DateOnly.FromDateTime(now.UtcDateTime)).AddDays(-7);

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();

        var portfolios = await db.Portfolios.AsNoTracking()
            .Where(p => p.State == PublicationState.Published)
            .Select(p => p.Id)
            .ToListAsync(ct);

        var written = 0;
        foreach (var portfolioId in portfolios)
        {
            var due = new WeeklyDigestDue(portfolioId, weekStart, now);
            db.Outbox.Add(new OutboxMessage
            {
                MessageId = MessageIdFor(portfolioId, weekStart),
                Type = nameof(WeeklyDigestDue),
                Payload = JsonStore.WriteObject(due),
                OccurredAt = now,
            });

            try
            {
                await db.SaveChangesAsync(ct);
                written++;
            }
            catch (DbUpdateException)
            {
                // Already written for this week, by this run or another. The row is the record.
                db.ChangeTracker.Clear();
            }
        }

        return written;
    }

    /// <summary>One id per portfolio per week, so the outbox's unique index is the once-only rule.</summary>
    public static Guid MessageIdFor(PortfolioId portfolioId, DateOnly weekStart)
    {
        var bytes = portfolioId.Value.ToByteArray();
        var day = weekStart.DayNumber;
        bytes[0] ^= (byte)(day & 0xFF);
        bytes[1] ^= (byte)((day >> 8) & 0xFF);
        bytes[2] ^= (byte)((day >> 16) & 0xFF);
        bytes[3] ^= 0x5A;
        return new Guid(bytes);
    }
}
