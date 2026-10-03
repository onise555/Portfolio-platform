using Folio.Domain.Common;
using Folio.Domain.Visits;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Visits;

/// <summary>
/// Turns the raw sessions into daily rollups, then forgets the raw sessions SPEC 23 says to forget.
///
/// <para>Two halves, in that order and in that order on purpose. The rollup pass recomputes every
/// (portfolio, day) that any session touched since the previous pass; the retention pass then
/// deletes sessions last seen before the window. A session is therefore always counted before it
/// is removed, including on the first pass after a long outage, because "since the previous pass"
/// is "since forever" when there was none.</para>
///
/// <para>Deletes go through the change tracker rather than a set-based statement, for the reason
/// <c>PortfolioCascade</c> gives: the concurrency stamp is a shadow property, and the interceptors
/// that keep the audit log and the outbox honest only see what the tracker sees. Batched, so a
/// first sweep over a long backlog is many small transactions rather than one that holds a lock
/// for a minute.</para>
///
/// <para>Modelled on <c>LinkRotChecker</c>: options from one section, a start delay, a
/// single-flight gate, and an internal <see cref="RunOnce"/> a test can drive without a timer.</para>
/// </summary>
public sealed class VisitRollupJob : BackgroundService
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<VisitOptions> _options;
    private readonly ILogger<VisitRollupJob> _logger;

    /// <summary>When the previous pass began. Null on a fresh process, which means "everything".</summary>
    private DateTimeOffset? _previousPass;

    public VisitRollupJob(
        IServiceScopeFactory scopeFactory, IOptions<VisitOptions> options, ILogger<VisitRollupJob> logger)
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
            _logger.LogInformation("Visit rollups and retention are switched off.");
            return;
        }

        try
        {
            await Task.Delay(options.StartDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (await OneAtATime.WaitAsync(TimeSpan.Zero, stoppingToken))
            {
                try
                {
                    var report = await RunOnce(stoppingToken);

                    if (report.Rollups > 0 || report.Deleted > 0)
                        _logger.LogInformation(
                            "Visit rollup: {Rollups} day(s) recomputed, {Deleted} session(s) past retention removed.",
                            report.Rollups, report.Deleted);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Visit rollup pass failed; it will run again after the interval.");
                }
                finally
                {
                    OneAtATime.Release();
                }
            }

            try
            {
                await Task.Delay(options.RollupInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public sealed record Report(int Rollups, int Deleted);

    /// <summary>One pass: rollups first, then retention. Internal so a test can run it without waiting an hour.</summary>
    internal async Task<Report> RunOnce(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var options = _options.Value;

        var now = clock.UtcNow;
        var rollups = await RollUp(db, now, ct);
        var deleted = await Forget(db, now.AddDays(-Math.Max(1, options.RetentionDays)), options.RetentionBatchSize, ct);

        _previousPass = now;
        return new Report(rollups, deleted);
    }

    private async Task<int> RollUp(FolioDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        // A day's rollup is rebuilt when any session touched it since the previous pass. A
        // session spanning midnight touches two days; the day before the previous pass is
        // included so a batch that arrived just before the pass began is not missed by it.
        var since = _previousPass?.AddDays(-1) ?? DateTimeOffset.MinValue;

        var touched = await db.VisitSessions.AsNoTracking()
            .Where(s => s.LastSeenAt >= since)
            .Select(s => new { s.PortfolioId, s.StartedAt, s.LastSeenAt })
            .ToListAsync(ct);

        var days = new HashSet<(PortfolioId Portfolio, DateOnly Day)>();

        foreach (var s in touched)
        {
            var first = DateOnly.FromDateTime(s.StartedAt.UtcDateTime);
            var last = DateOnly.FromDateTime(s.LastSeenAt.UtcDateTime);

            // A session cannot honestly span more than a few days; a clock that says otherwise
            // is not a reason to recompute a year.
            if (last < first || last.DayNumber - first.DayNumber > 7) last = first;

            for (var day = first; day <= last; day = day.AddDays(1))
                days.Add((s.PortfolioId, day));
        }

        foreach (var (portfolioId, day) in days.OrderBy(d => d.Day))
        {
            ct.ThrowIfCancellationRequested();

            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var end = start.AddDays(1);

            // Every session overlapping the day, not only the ones touched since the previous
            // pass: a day is a sum, and a sum recomputed from half its terms is wrong.
            var sessions = await db.VisitSessions.AsNoTracking()
                .Where(s => s.PortfolioId == portfolioId && s.LastSeenAt >= start && s.StartedAt < end)
                .ToListAsync(ct);

            var existing = await db.VisitDailyRollups
                .FirstOrDefaultAsync(r => r.PortfolioId == portfolioId && r.Date == day, ct);

            if (existing is null)
                db.VisitDailyRollups.Add(VisitDailyRollup.Build(portfolioId, day, sessions, now));
            else
                existing.Refresh(sessions, now);
        }

        await db.SaveChangesAsync(ct);
        return days.Count;
    }

    private static async Task<int> Forget(FolioDbContext db, DateTimeOffset cutoff, int batchSize, CancellationToken ct)
    {
        var deleted = 0;
        var batch = Math.Max(1, batchSize);

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            var stale = await db.VisitSessions
                .Where(s => s.LastSeenAt < cutoff)
                .OrderBy(s => s.LastSeenAt)
                .Take(batch)
                .ToListAsync(ct);

            if (stale.Count == 0) return deleted;

            db.VisitSessions.RemoveRange(stale);
            await db.SaveChangesAsync(ct);
            deleted += stale.Count;

            if (stale.Count < batch) return deleted;
        }
    }
}
