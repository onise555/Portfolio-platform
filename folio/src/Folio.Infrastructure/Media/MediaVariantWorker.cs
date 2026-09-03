using Folio.Application.Abstractions;
using Folio.Domain.Media;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Media;

public sealed class MediaVariantOptions
{
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(1);
    public int BatchSize { get; set; } = 5;
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Produces the resized copies of an image that a page should actually serve.
///
/// <para>ARCHITECTURE 12 asks that media processing sit on a persistent queue rather than block a
/// request, and it already does — the queue is the database. An image asset with no variants
/// <em>is</em> the work item: durable, visible, and picked up again after a crash without a
/// message ever having been in flight. Adding an event and a handler would have been a second
/// record of a fact the first one already states.</para>
///
/// <para>Not done during upload, for the reason that argument implies: eight encodings of a large
/// photograph is seconds of work, and an owner waiting on an HTTP response should not be paying
/// for it. The upload stores the original and returns; the page serves that original until this
/// has run, which is slower and never broken.</para>
///
/// <para>Modelled on <c>ScheduledPublisher</c>, single-flight gate included: two instances would
/// each load the same assets and each write the same files.</para>
/// </summary>
public sealed class MediaVariantWorker : BackgroundService
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<MediaVariantOptions> _options;
    private readonly ILogger<MediaVariantWorker> _logger;

    public MediaVariantWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<MediaVariantOptions> options,
        ILogger<MediaVariantWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Value.Enabled)
        {
            _logger.LogInformation("Media variant generation is switched off.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await GenerateWhatIsMissing(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad asset must not stop every future one.
                _logger.LogError(ex, "A media variant pass failed.");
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

    private async Task GenerateWhatIsMissing(CancellationToken ct)
    {
        if (!await OneAtATime.WaitAsync(TimeSpan.Zero, ct)) return;

        try
        {
            using var scope = _scopeFactory.CreateScope();

            var db = scope.ServiceProvider.GetRequiredService<FolioDbContext>();
            var storage = scope.ServiceProvider.GetRequiredService<IMediaStorage>();
            var resizer = scope.ServiceProvider.GetRequiredService<IImageVariants>();

            // Images only, and only those that have never been through here. Variants live in a
            // JSON column, so the emptiness is checked in memory after a narrow load rather than
            // in SQL - the set is small by construction, because it shrinks every pass.
            var candidates = await db.MediaAssets
                .Where(m => m.Kind == MediaKind.Image)
                .OrderBy(m => m.Id)
                .Take(_options.Value.BatchSize * 8)
                .ToListAsync(ct);

            var pending = candidates.Where(m => m.Variants.Count == 0)
                .Take(_options.Value.BatchSize)
                .ToList();

            if (pending.Count == 0) return;

            foreach (var asset in pending)
            {
                ct.ThrowIfCancellationRequested();

                var content = await storage.Open(asset.StorageKey, ct);

                if (content is null)
                {
                    _logger.LogWarning(
                        "Media {Asset} has no bytes at {Key}; no variants can be made.",
                        asset.Id.Value, asset.StorageKey);
                    continue;
                }

                await using (content)
                {
                    var generated = await resizer.Generate(content, ct);

                    if (generated.Count == 0) continue;

                    var stored = new List<MediaVariant>();

                    foreach (var variant in generated)
                    {
                        // Derived from the original's key so the two travel together, and so a
                        // second pass over the same asset would overwrite rather than accumulate.
                        var key = $"{Strip(asset.StorageKey)}-{variant.Width}.{variant.Extension}";

                        await using var bytes = new MemoryStream(variant.Bytes);
                        var written = await storage.Save(bytes, key, ct);

                        if (written.IsFailure)
                        {
                            _logger.LogWarning(
                                "Media {Asset}: a {Width}px {Format} could not be stored ({Code}).",
                                asset.Id.Value, variant.Width, variant.Format, written.Error.Code);
                            continue;
                        }

                        var record = MediaVariant.Create(
                            Enum.Parse<MediaVariantFormat>(variant.Format),
                            variant.Width, written.Value.StorageKey, variant.Bytes.LongLength);

                        if (record.IsSuccess) stored.Add(record.Value);
                    }

                    if (stored.Count == 0) continue;

                    var replaced = asset.ReplaceVariants(stored);

                    if (replaced.IsFailure)
                    {
                        _logger.LogWarning(
                            "Media {Asset}: the domain refused the variants ({Code}).",
                            asset.Id.Value, replaced.Error.Code);
                        continue;
                    }

                    _logger.LogInformation(
                        "Media {Asset}: {Count} variant(s) generated.", asset.Id.Value, stored.Count);
                }
            }

            await db.SaveChangesAsync(ct);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>The key without its extension, so "covers/a.png" becomes "covers/a".</summary>
    private static string Strip(string key)
    {
        var dot = key.LastIndexOf('.');
        var slash = key.LastIndexOf('/');
        return dot > slash && dot > 0 ? key[..dot] : key;
    }
}
