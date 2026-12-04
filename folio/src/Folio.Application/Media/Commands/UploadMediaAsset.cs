using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Application.Media;

public sealed record UploadMediaAssetCommand(
    Guid ActorId, Stream Content, string FileName, string? AltText) : ICommand<MediaAssetDto>;

/// <summary>
/// Stores the bytes, then records the asset. The order matters: the domain refuses an image
/// without alt text, so a missing description fails before anything is written, and the disk
/// never accumulates files no aggregate points at.
/// </summary>
public sealed class UploadMediaAssetHandler : ICommandHandler<UploadMediaAssetCommand, MediaAssetDto>
{
    internal static readonly Error VideoUnreadable = new("media.video_unreadable",
        "The video's running time could not be read from the file; export it again as MP4 (H.264) or WebM and upload that.");

    /// <summary>
    /// Ordinal: a MIME type is ASCII, and a culture-sensitive comparison here answers
    /// differently on a Turkish locale - where the uploaded video quietly becomes an image.
    /// </summary>
    internal static MediaKind KindOf(string contentType) =>
        contentType.StartsWith("video/", StringComparison.Ordinal) ? MediaKind.Video
        : contentType.StartsWith("model/", StringComparison.Ordinal) ? MediaKind.Model
        : MediaKind.Image;

    private readonly IMediaStorage _storage;
    private readonly IMediaAssetRepository _media;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    private readonly IPortfolioRepository? _portfolios;
    private readonly MediaLibraryLimit? _limit;

    public UploadMediaAssetHandler(
        IMediaStorage storage, IMediaAssetRepository media, IUserRepository users, IUnitOfWork uow,
        IPortfolioRepository? portfolios = null, MediaLibraryLimit? limit = null)
    {
        _storage = storage;
        _media = media;
        _users = users;
        _uow = uow;
        _portfolios = portfolios;
        _limit = limit;
    }

    public async Task<Result<MediaAssetDto>> Handle(UploadMediaAssetCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<MediaAssetDto>.Fail(actor.Error);

        var stored = await _storage.Save(c.Content, c.FileName, ct);
        if (stored.IsFailure) return Result<MediaAssetDto>.Fail(stored.Error);

        var file = stored.Value;
        var kind = KindOf(file.ContentType);

        // A video has to know how long it runs, and the only honest source is the file. When its
        // container did not say, the refusal says that - rather than the domain's "a video has to
        // know how long it runs", which reads as the owner's mistake and offers no way out.
        if (kind == MediaKind.Video && file.DurationMs is null)
        {
            await _storage.Delete(file.StorageKey, ct);
            return Result<MediaAssetDto>.Fail(VideoUnreadable);
        }

        // Into the library the uploader works in: a collaborator's picture is the owner's (docs/ROLES.md).
        // Its size is known once it is stored, so a file the library has no room for is weighed
        // there and removed again.
        var library = await MediaAccess.LibraryOf(_portfolios, c.ActorId, ct);
        var room = await MediaRoom.Fits(_media, _limit, library, file.Length, 0, ct);
        if (room.IsFailure)
        {
            await _storage.Delete(file.StorageKey, ct);
            return Result<MediaAssetDto>.Fail(room.Error);
        }

        var asset = MediaAsset.Create(library, kind, file.StorageKey, c.AltText, file.Width, file.Height,
            durationMs: file.DurationMs, bytes: file.Length, contentType: file.ContentType);
        if (asset.IsFailure)
        {
            // The domain rejected it, so the bytes have no owner — do not leave them behind.
            await _storage.Delete(file.StorageKey, ct);
            return Result<MediaAssetDto>.Fail(asset.Error);
        }

        asset.Value.RecordFileName(c.FileName);
        _media.Add(asset.Value);
        await _uow.SaveChangesAsync(ct);

        return Result<MediaAssetDto>.Ok(EngagementProjection.ToDto(asset.Value));
    }
}

/// <summary>
/// A new file behind an existing asset - a better export of the same picture, a re-cut clip -
/// keeping its id, alt text and every place that uses it, so nothing that points at the asset
/// has to be edited. The old file and its renditions are deleted once the new one is saved.
/// </summary>
public sealed record ReplaceMediaFileCommand(Guid ActorId, Guid MediaId, Stream Content, string FileName)
    : ICommand<MediaAssetDto>;

/// <summary>
/// Saved before the old bytes are deleted, and outside the command transaction for that reason:
/// the row has to be committed pointing at the new file before the old one can safely go. A
/// failed save leaves the old file serving and the new one orphaned, which costs disk space;
/// the other order could leave the row pointing at nothing.
/// </summary>
public sealed class ReplaceMediaFileHandler
    : ICommandHandler<ReplaceMediaFileCommand, MediaAssetDto>, Behaviors.IWritesOutsideTransaction
{
    private readonly IMediaStorage _storage;
    private readonly IMediaAssetRepository _media;
    private readonly IUnitOfWork _uow;
    private readonly MediaLibraryLimit? _limit;
    private readonly ILogger<ReplaceMediaFileHandler> _logger;

    public ReplaceMediaFileHandler(IMediaStorage storage, IMediaAssetRepository media, IUnitOfWork uow,
        MediaLibraryLimit? limit = null, ILogger<ReplaceMediaFileHandler>? logger = null)
    {
        _storage = storage;
        _media = media;
        _uow = uow;
        _limit = limit;
        _logger = logger ?? NullLogger<ReplaceMediaFileHandler>.Instance;
    }

    public async Task<Result<MediaAssetDto>> Handle(ReplaceMediaFileCommand c, CancellationToken ct)
    {
        var asset = await MediaAccess.ForOwner(_media, c.MediaId, c.ActorId, ct);
        if (asset.IsFailure) return Result<MediaAssetDto>.Fail(asset.Error);

        var stored = await _storage.Save(c.Content, c.FileName, ct);
        if (stored.IsFailure) return Result<MediaAssetDto>.Fail(stored.Error);

        var file = stored.Value;
        var kind = UploadMediaAssetHandler.KindOf(file.ContentType);

        if (kind == MediaKind.Video && file.DurationMs is null)
        {
            await _storage.Delete(file.StorageKey, ct);
            return Result<MediaAssetDto>.Fail(UploadMediaAssetHandler.VideoUnreadable);
        }

        // The old file leaves as the new one arrives: only the difference needs the room.
        var room = await MediaRoom.Fits(_media, _limit, asset.Value.OwnerId, file.Length, asset.Value.Bytes ?? 0, ct);
        if (room.IsFailure)
        {
            await _storage.Delete(file.StorageKey, ct);
            return Result<MediaAssetDto>.Fail(room.Error);
        }

        var previous = asset.Value.Variants.Select(v => v.StorageKey).Prepend(asset.Value.StorageKey).ToList();

        var replaced = asset.Value.ReplaceFile(kind, file.StorageKey, file.Width, file.Height,
            file.Length, file.ContentType, file.DurationMs);
        if (replaced.IsFailure)
        {
            await _storage.Delete(file.StorageKey, ct);
            return Result<MediaAssetDto>.Fail(replaced.Error);
        }

        asset.Value.RecordFileName(c.FileName);
        await _uow.SaveChangesAsync(ct);

        // Per key, and a file the system holds open is left, not thrown: the asset already points at
        // the new file, so the replace has happened - an old file still being served or resized when
        // its turn came answered 500 for a change that had been made (found by the API sweep).
        // What stays behind is a leak to sweep, as DeleteMediaAssetHandler leaves one.
        foreach (var key in previous.Where(k => !string.Equals(k, file.StorageKey, StringComparison.Ordinal)))
        {
            try
            {
                await _storage.Delete(key, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Media asset {MediaId} has its new file; the old file {StorageKey} could not be deleted.",
                    asset.Value.Id.Value, key);
            }
        }

        return Result<MediaAssetDto>.Ok(EngagementProjection.ToDto(asset.Value));
    }
}
