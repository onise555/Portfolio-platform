using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Media;

/// <summary>
/// One media asset, read by the person who owns it.
///
/// <para>It used to take no actor at all. The route requires a signed-in caller, so the hole was
/// not open to the public - but authentication is not ownership, and any second account could read
/// any asset it could name: alt text, dimensions, licence, attribution, and the storage key the
/// file itself is served from.</para>
///
/// <para>ARCHITECTURE 09 predicts exactly this. Its complaint about authorization living in a
/// hundred handlers is not that the checks are wrong; it is that one of them will be missing, and
/// nothing about a missing check looks like anything.</para>
/// </summary>
public sealed record GetMediaAssetQuery(Guid ActorId, Guid MediaId) : IQuery<MediaAssetDto>;

/// <summary>
/// Public on purpose, and only by id. A published page has to resolve the ids embedded in its
/// own content, and an id is not guessable — whereas listing the library is enumeration.
/// </summary>
public sealed class GetMediaAssetHandler : IQueryHandler<GetMediaAssetQuery, MediaAssetDto>
{
    private readonly IMediaAssetRepository _media;

    public GetMediaAssetHandler(IMediaAssetRepository media) => _media = media;

    public async Task<Result<MediaAssetDto>> Handle(GetMediaAssetQuery q, CancellationToken ct)
    {
        var asset = await _media.GetById(new MediaId(q.MediaId), ct);
        // Not-found rather than forbidden for an asset somebody else owns: whether an id exists
        // is not a signed-in stranger's business either.
        return asset is null || asset.OwnerId.Value != q.ActorId
            ? Result<MediaAssetDto>.Fail(ApplicationErrors.MediaNotFound)
            : Result<MediaAssetDto>.Ok(EngagementProjection.ToDto(asset));
    }
}

public sealed record ListMediaAssetsQuery(Guid ActorId, string? Kind, int? Page, int? Size)
    : IQuery<Page<MediaAssetDto>>;

public sealed class ListMediaAssetsHandler : IQueryHandler<ListMediaAssetsQuery, Page<MediaAssetDto>>
{
    private readonly IMediaAssetRepository _media;
    private readonly IUserRepository _users;

    public ListMediaAssetsHandler(IMediaAssetRepository media, IUserRepository users)
    {
        _media = media;
        _users = users;
    }

    public async Task<Result<Page<MediaAssetDto>>> Handle(ListMediaAssetsQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, q.ActorId, ct);
        if (actor.IsFailure) return Result<Page<MediaAssetDto>>.Fail(actor.Error);

        var kind = Mapping.ToOptionalEnum<MediaKind>(q.Kind, "media.kind");
        if (kind.IsFailure) return Result<Page<MediaAssetDto>>.Fail(kind.Error);

        var page = await _media.List(actor.Value.Id, kind.Value, PageRequest.Of(q.Page, q.Size), ct);
        return Result<Page<MediaAssetDto>>.Ok(page.Map(EngagementProjection.ToDto));
    }
}
