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

    /// <summary>
    /// A file to read or describe, for its owner or for someone who helps on one of the owner's
    /// portfolios (docs/ROLES.md) - the library is the portfolio's, shared with whoever helps on it.
    /// </summary>
    public static async Task<Result<MediaAsset>> ForEditor(
        IMediaAssetRepository media, IPortfolioRepository? portfolios, Guid mediaId, Guid actorId, CancellationToken ct)
    {
        var asset = await media.GetById(new MediaId(mediaId), ct);
        if (asset is null) return Result<MediaAsset>.Fail(ApplicationErrors.MediaNotFound);
        if (asset.OwnerId.Value == actorId) return Result<MediaAsset>.Ok(asset);

        var helped = portfolios is null ? [] : await portfolios.ListCollaboratingOn(new UserId(actorId), ct);
        return helped.Any(p => p.OwnerId == asset.OwnerId)
            ? Result<MediaAsset>.Ok(asset)
            : Result<MediaAsset>.Fail(ApplicationErrors.MediaNotFound);
    }

    /// <summary>
    /// Whose library an account works in: its own - or, for someone who helps on a portfolio, the
    /// owner's, so a picture they add belongs to the portfolio's owner and stays when they go
    /// (docs/ROLES.md). A collaborator owns no portfolio; the first they help on decides.
    /// </summary>
    public static async Task<UserId> LibraryOf(IPortfolioRepository? portfolios, Guid actorId, CancellationToken ct)
    {
        if (portfolios is null) return new UserId(actorId);
        var helped = await portfolios.ListCollaboratingOn(new UserId(actorId), ct);
        return helped.Count > 0 ? helped[0].OwnerId : new UserId(actorId);
    }
}
