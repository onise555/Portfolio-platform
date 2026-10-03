using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Media;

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
    private readonly IMediaStorage _storage;
    private readonly IMediaAssetRepository _media;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public UploadMediaAssetHandler(
        IMediaStorage storage, IMediaAssetRepository media, IUserRepository users, IUnitOfWork uow)
    {
        _storage = storage;
        _media = media;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<MediaAssetDto>> Handle(UploadMediaAssetCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<MediaAssetDto>.Fail(actor.Error);

        var stored = await _storage.Save(c.Content, c.FileName, ct);
        if (stored.IsFailure) return Result<MediaAssetDto>.Fail(stored.Error);

        var file = stored.Value;
        // Ordinal: a MIME type is ASCII, and a culture-sensitive comparison here answers
        // differently on a Turkish locale - where the uploaded video quietly becomes an image.
        var kind = file.ContentType.StartsWith("video/", StringComparison.Ordinal) ? MediaKind.Video
            : file.ContentType.StartsWith("model/", StringComparison.Ordinal) ? MediaKind.Model
            : MediaKind.Image;

        var asset = MediaAsset.Create(actor.Value.Id, kind, file.StorageKey, c.AltText, file.Width, file.Height);
        if (asset.IsFailure)
        {
            // The domain rejected it, so the bytes have no owner — do not leave them behind.
            await _storage.Delete(file.StorageKey, ct);
            return Result<MediaAssetDto>.Fail(asset.Error);
        }

        _media.Add(asset.Value);
        await _uow.SaveChangesAsync(ct);

        return Result<MediaAssetDto>.Ok(EngagementProjection.ToDto(asset.Value));
    }
}
