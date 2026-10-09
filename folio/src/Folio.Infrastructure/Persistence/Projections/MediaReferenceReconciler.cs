using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Persistence.Projections;

/// <summary>
/// Once at start, the media projection is brought back in step with what the pieces and the
/// portfolio actually hold.
///
/// <para>The projection is written on save, by the rules of the day it was written. When a rule
/// grows - a board's pictures were added to it after boards already had pictures - every row saved
/// before the change stays as it was until that piece is saved again, and the library tells the
/// owner a picture is unused while a board still shows it. Recomputing the two owners whose media
/// lists have grown (pieces, the bin included, and the portfolio) on start costs a handful of
/// reads for one owner's site and makes every rule change take effect without a migration.</para>
///
/// <para>Never fatal: a database that is not ready yet, or a read that fails, is logged and the
/// site starts as it would have; the next start tries again.</para>
/// </summary>
public sealed class MediaReferenceReconciler : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<MediaReferenceReconciler> _logger;

    public MediaReferenceReconciler(IServiceScopeFactory scopes, ILogger<MediaReferenceReconciler> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // After the schema is in place and the first requests are served.
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
            var changed = await ProjectionSyncInterceptor.ReconcileMedia(db, stoppingToken);
            if (changed > 0)
                _logger.LogInformation("The media projection was out of step: {Changed} row(s) brought back in line.", changed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Logged and swallowed: a reconciliation that fails must not stop the site starting.
            _logger.LogWarning(ex, "The media projection could not be reconciled at start; the next start tries again.");
        }
    }
}
