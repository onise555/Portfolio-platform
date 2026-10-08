using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Media;

/// <summary>
/// Discards chunked uploads nobody completed. A browser that closed at part forty leaves forty
/// parts on disk and a receipt in the table; after a day neither will be resumed, and without
/// this they stay for as long as the system runs.
/// </summary>
public sealed class MediaUploadSweeper : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<MediaStorageOptions> _options;
    private readonly ILogger<MediaUploadSweeper> _logger;

    public MediaUploadSweeper(IServiceScopeFactory scopeFactory, IOptions<MediaStorageOptions> options, ILogger<MediaUploadSweeper> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var discarded = await Sweep(stoppingToken);
                if (discarded > 0) _logger.LogInformation("Discarded {Count} abandoned upload(s).", discarded);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Upload sweep failed; retrying after the sweep interval.");
            }

            try { await Task.Delay(_options.Value.UploadSweepInterval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    internal async Task<int> Sweep(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var uploads = scope.ServiceProvider.GetRequiredService<IMediaUploadRepository>();
        var staging = scope.ServiceProvider.GetRequiredService<IUploadStaging>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        var stale = await uploads.ListStartedBefore(clock.UtcNow - _options.Value.UploadRetention, ct);
        foreach (var upload in stale)
        {
            uploads.Remove(upload);
            await staging.Discard(upload.Id.Value, ct);
        }
        if (stale.Count > 0) await uow.SaveChangesAsync(ct);
        return stale.Count;
    }
}
