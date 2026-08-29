using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Common;

public static class MediaAccess
{
    public static async Task<Result<MediaAsset>> ForOwner(
        IMediaAssetRepository media, Guid mediaId, Guid actorId, CancellationToken ct)
    {
        var asset = await media.GetById(new MediaId(mediaId), ct);
        if (asset is null) return Result<MediaAsset>.Fail(ApplicationErrors.MediaNotFound);

        // Answering "not found" rather than "forbidden" for someone else's asset: an id is not
        // guessable, and confirming that one exists is itself a small leak.
        if (asset.OwnerId.Value != actorId) return Result<MediaAsset>.Fail(ApplicationErrors.MediaNotFound);

        return Result<MediaAsset>.Ok(asset);
    }
}
