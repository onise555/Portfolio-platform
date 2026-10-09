using Folio.Domain.Common;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Visits;

/// <summary>
/// Once at start, the visit rows written before a shared link's address was kept without its
/// token are rewritten without it.
///
/// <para>A shared link is opened at <c>/s/{token}</c>, and the token is the link: whoever holds it
/// can open what it shares. Page visits used to keep that path whole, so every token a reader
/// opened sat in the sessions' and the daily roll-ups' JSON and was printed on the Visits screen.
/// A visit now keeps <c>/s</c> (<see cref="Domain.Visits.PageVisit.Scrub"/>), the JSON readers
/// strip a token from anything older, and this pass writes the stripped JSON back, so no token
/// stays on disk for a backup or a copied database to carry.</para>
///
/// <para>Only the rows that hold one are read: a <c>LIKE</c> on the two JSON columns finds them,
/// and each is loaded by its key, marked changed and saved - the reader has already stripped it.
/// Never fatal; a failure is logged and the next start tries again.</para>
/// </summary>
public sealed class VisitTokenScrubber : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<VisitTokenScrubber> _logger;

    public VisitTokenScrubber(IServiceScopeFactory scopes, ILogger<VisitTokenScrubber> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
            var changed = await Scrub(db, stoppingToken);
            if (changed > 0 && _logger.IsEnabled(LogLevel.Information))
                _logger.LogInformation("Shared-link tokens were taken out of {Changed} visit row(s).", changed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Visit rows could not be scrubbed of shared-link tokens at start; the next start tries again.");
        }
    }

    /// <summary>Rewrites every session and roll-up whose JSON still names a token. Answers how many rows.</summary>
    public static async Task<int> Scrub(FolioDbContext db, CancellationToken ct)
    {
        var sessionIds = await db.Database
            .SqlQueryRaw<Guid>("SELECT Id AS Value FROM VisitSessions WHERE PathJson LIKE '%/s/%'")
            .ToListAsync(ct);
        var rollupIds = await db.Database
            .SqlQueryRaw<Guid>("SELECT Id AS Value FROM VisitDailyRollups WHERE TopPagesJson LIKE '%/s/%'")
            .ToListAsync(ct);

        var changed = 0;
        foreach (var id in sessionIds)
        {
            var session = await db.VisitSessions.FindAsync([new VisitSessionId(id)], ct);
            if (session is null) continue;
            db.Entry(session).Property("_path").IsModified = true;
            changed++;
        }

        foreach (var id in rollupIds)
        {
            var rollup = await db.VisitDailyRollups.FindAsync([new VisitRollupId(id)], ct);
            if (rollup is null) continue;
            db.Entry(rollup).Property(r => r.TopPages).IsModified = true;
            changed++;
        }

        if (changed > 0) await db.SaveChangesAsync(ct);
        return changed;
    }
}
