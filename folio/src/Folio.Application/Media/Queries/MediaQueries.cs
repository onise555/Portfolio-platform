using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Media;

public sealed record GetMediaAssetQuery(Guid MediaId) : IQuery<MediaAssetDto>;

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
        return asset is null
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
