using Folio.Application.Abstractions;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Seo;

/// <summary>
/// The card drawn for a piece goes with the piece.
///
/// <para>OpenGraphCardWriter files the card in the owner's library like any picture, and the piece
/// names it as its share image. Deleting the piece for good let go of the name and left the card: a
/// 1200 by 630 picture of a title that no longer exists, in the library and on the disk, one per
/// piece that was ever published and deleted - found by the verify tools, which publish and delete
/// a piece on every run.</para>
///
/// <para>Only a card this system drew (<see cref="OpenGraphCardWriter.IsDrawn"/>), and only when
/// nothing uses it any more: a photograph the owner chose as the share image is theirs and stays,
/// and a card that also became another piece's cover stays with that piece. Idempotent: a second
/// delivery finds the card gone and does nothing.</para>
/// </summary>
public sealed class WorkItemDeletedCardCleanup : IOutboxMessageHandler
{
    private readonly FolioDbContext _db;
    private readonly IReferenceGuard _guard;
    private readonly IMediaStorage _storage;
    private readonly ILogger<WorkItemDeletedCardCleanup> _logger;

    public WorkItemDeletedCardCleanup(
        FolioDbContext db, IReferenceGuard guard, IMediaStorage storage, ILogger<WorkItemDeletedCardCleanup> logger)
    {
        _db = db;
        _guard = guard;
        _storage = storage;
        _logger = logger;
    }

    public string EventType => nameof(WorkItemDeleted);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<WorkItemDeleted>(message.Payload);
        if (payload.OgImage is not { } og) return;

        var card = await _db.MediaAssets.FirstOrDefaultAsync(m => m.Id == og, ct);
        if (card is null || !OpenGraphCardWriter.IsDrawn(card)) return;

        if (await _guard.CountUsages(ReferencedResource.Media, og.Value, ct) > 0) return;

        // The keys before the row goes, as DeleteMediaAssetHandler reads them: the original and
        // every size made from it are separate files.
        var keys = new List<string> { card.StorageKey };
        keys.AddRange(card.Variants.Select(v => v.StorageKey));

        _db.MediaAssets.Remove(card);
        await _db.SaveChangesAsync(ct);

        // After the commit, per key, so one locked file does not keep the rest: a file left behind
        // is a leak to sweep, never a page pointing at a picture that is gone.
        foreach (var key in keys)
        {
            try
            {
                await _storage.Delete(key, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "The card file {Key} could not be deleted; the row is gone.", key);
            }
        }

        _logger.LogInformation("The card drawn for deleted work item {WorkItemId} went with it.", payload.WorkItemId.Value);
    }
}
