using Folio.Application.Abstractions;
using Folio.Domain.Media;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SkiaSharp;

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

            // Images only, and only those still waiting. The status lives in the same JSON
            // column as the ladder, so it is checked in memory after a narrow load rather than in
            // SQL - the set is small by construction, because every pass moves what it touches
            // to Ready or Failed and never sees it again.
            var candidates = await db.MediaAssets
                .Where(m => m.Kind == MediaKind.Image)
                .OrderBy(m => m.Id)
                .Take(_options.Value.BatchSize * 8)
                .ToListAsync(ct);

            var pending = candidates.Where(m => m.Status == MediaStatus.Processing)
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
                    GiveUp(asset, "The stored file is missing, so nothing can be resized.");
                    continue;
                }

                await using (content)
                {
                    // Read once, used three times. The bytes are here for the resizer anyway, and
                    // a checksum and a placeholder each need exactly the same read - fetching the
                    // object again for either would be paying twice for one download.
                    using var bytes = new MemoryStream();
                    await content.CopyToAsync(bytes, ct);

                    var raw = bytes.ToArray();
                    Describe(asset, raw);

                    // Decoded once here to tell two empty results apart. The resizer answers with
                    // nothing both for a file Skia cannot read and for an image narrower than the
                    // smallest size a page asks for - and only the first of those is a failure.
                    // The second is finished: the original serves, and there is nothing to make.
                    if (!Decodes(raw))
                    {
                        GiveUp(asset, "The file could not be decoded as an image.");
                        continue;
                    }

                    bytes.Position = 0;
                    var generated = await resizer.Generate(bytes, ct);

                    if (generated.Count == 0)
                    {
                        asset.MarkReady();
                        _logger.LogInformation(
                            "Media {Asset}: nothing to resize; the original serves.", asset.Id.Value);
                        continue;
                    }

                    var stored = new List<MediaVariant>();

                    foreach (var variant in generated)
                    {
                        // Derived from the original's key so the two travel together, and so a
                        // second pass over the same asset would overwrite rather than accumulate.
                        var key = $"{Strip(asset.StorageKey)}-{variant.Width}.{variant.Extension}";

                        await using var encoded = new MemoryStream(variant.Bytes);
                        var written = await storage.Save(encoded, key, ct);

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

                    if (stored.Count == 0)
                    {
                        GiveUp(asset, "No resized copy could be stored.");
                        continue;
                    }

                    // Ready follows from the ladder: ReplaceVariants moves the status itself.
                    var replaced = asset.ReplaceVariants(stored);

                    if (replaced.IsFailure)
                    {
                        _logger.LogWarning(
                            "Media {Asset}: the domain refused the variants ({Code}).",
                            asset.Id.Value, replaced.Error.Code);
                        GiveUp(asset, $"The resized copies were refused: {replaced.Error.Message}");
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

    /// <summary>
    /// The checksum and the placeholder, both computed from the bytes already in hand.
    ///
    /// <para>ARCHITECTURE 10 asks for a blurhash placeholder so a page loads with no layout shift,
    /// and BUILD-PLAN L4 asks for a checksum so the same file uploaded twice is recognisable as
    /// one file. Both fields existed and both were settable through the API; nothing computed
    /// either, so in practice both were always null and the features they carry never ran.</para>
    ///
    /// <para>Neither failure is worth abandoning an upload over. A missing placeholder costs a
    /// layout shift; a missing checksum costs a duplicate nobody notices.</para>
    /// </summary>
    private void Describe(MediaAsset asset, byte[] bytes)
    {
        if (asset.Checksum is null)
        {
            var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))
                .ToLowerInvariant();

            var recorded = asset.SetLibraryDetails(
                asset.Title, asset.OriginalFileName, digest, asset.License, asset.Attribution);

            if (recorded.IsFailure)
                _logger.LogWarning("Media {Asset}: the checksum was refused ({Code}).",
                    asset.Id.Value, recorded.Error.Code);
        }

        if (asset.Placeholder is not null) return;

        using var bitmap = SKBitmap.Decode(bytes);
        if (bitmap is null) return;

        if (BlurHash.Encode(bitmap) is not { } hash) return;

        var placed = asset.SetPlaceholder(hash);

        if (placed.IsFailure)
            _logger.LogWarning("Media {Asset}: the placeholder was refused ({Code}).",
                asset.Id.Value, placed.Error.Code);
    }

    /// <summary>
    /// SPEC 9's media row, the half that says "never" rather than "not yet". The reason is
    /// written on the asset so the admin can read it, which is the difference between a library
    /// entry that explains itself and one that is quietly broken. Logged at Warning as well,
    /// because an operator reads logs and an owner reads the library.
    /// </summary>
    private void GiveUp(MediaAsset asset, string reason)
    {
        var failed = asset.MarkFailed(reason);

        if (failed.IsFailure)
            _logger.LogWarning("Media {Asset}: the failure could not be recorded ({Code}).",
                asset.Id.Value, failed.Error.Code);
        else
            _logger.LogWarning("Media {Asset} failed processing: {Reason}", asset.Id.Value, reason);
    }

    private static bool Decodes(byte[] bytes)
    {
        using var bitmap = SKBitmap.Decode(bytes);
        return bitmap is not null;
    }

    /// <summary>The key without its extension, so "covers/a.png" becomes "covers/a".</summary>
    private static string Strip(string key)
    {
        var dot = key.LastIndexOf('.');
        var slash = key.LastIndexOf('/');
        return dot > slash && dot > 0 ? key[..dot] : key;
    }
}
