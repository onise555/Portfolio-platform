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
    private readonly IReferenceGuard _references;
    private readonly IPortfolioRepository? _portfolios;

    public GetMediaAssetHandler(IMediaAssetRepository media, IReferenceGuard references, IPortfolioRepository? portfolios = null)
    {
        _media = media;
        _references = references;
        _portfolios = portfolios;
    }

    public async Task<Result<MediaAssetDto>> Handle(GetMediaAssetQuery q, CancellationToken ct)
    {
        // Not-found rather than forbidden for an asset somebody else owns: whether an id exists
        // is not a signed-in stranger's business either. Someone who helps reads the owner's.
        var loaded = await MediaAccess.ForEditor(_media, _portfolios, q.MediaId, q.ActorId, ct);
        if (loaded.IsFailure) return Result<MediaAssetDto>.Fail(loaded.Error);
        var asset = loaded.Value;

        // The same count a delete is refused with, so the detail can say "used in 3 places"
        // before the owner tries.
        var usages = await _references.CountUsages(ReferencedResource.Media, q.MediaId, ct);
        var uploaded = await _media.UploadedAt(new[] { asset.Id }, ct);
        return Result<MediaAssetDto>.Ok(EngagementProjection.ToDto(asset, usages) with
        {
            UploadedAt = uploaded.TryGetValue(asset.Id, out var at) ? at : null
        });
    }
}

public sealed record ListMediaAssetsQuery(Guid ActorId, string? Kind, int? Page, int? Size, string? Text = null)
    : IQuery<Page<MediaAssetDto>>;

public sealed class ListMediaAssetsHandler : IQueryHandler<ListMediaAssetsQuery, Page<MediaAssetDto>>
{
    private readonly IMediaAssetRepository _media;
    private readonly IUserRepository _users;
    private readonly IReferenceGuard _guard;
    private readonly IPortfolioRepository? _portfolios;

    public ListMediaAssetsHandler(IMediaAssetRepository media, IUserRepository users, IReferenceGuard guard, IPortfolioRepository? portfolios = null)
    {
        _media = media;
        _users = users;
        _guard = guard;
        _portfolios = portfolios;
    }

    public async Task<Result<Page<MediaAssetDto>>> Handle(ListMediaAssetsQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, q.ActorId, ct);
        if (actor.IsFailure) return Result<Page<MediaAssetDto>>.Fail(actor.Error);

        var kind = Mapping.ToOptionalEnum<MediaKind>(q.Kind, "media.kind");
        if (kind.IsFailure) return Result<Page<MediaAssetDto>>.Fail(kind.Error);

        // Beyond a hundred characters a search is not a name; the rest is dropped, not refused.
        var text = q.Text?.Trim();
        if (text is { Length: > 100 }) text = text[..100];

        var library = await MediaAccess.LibraryOf(_portfolios, q.ActorId, ct);
        var page = await _media.List(library, kind.Value, PageRequest.Of(q.Page, q.Size), ct, text);

        // How many places use each asset, for the whole page in one read: the library shows which
        // files are safe to delete without opening them one by one.
        var usages = await _guard.CountMediaUsages(page.Items.Select(m => m.Id.Value).ToList(), ct);
        var uploaded = await _media.UploadedAt(page.Items.Select(m => m.Id).ToList(), ct);
        return Result<Page<MediaAssetDto>>.Ok(page.Map(m => EngagementProjection.ToDto(m, usages.GetValueOrDefault(m.Id.Value)) with
        {
            UploadedAt = uploaded.TryGetValue(m.Id, out var at) ? at : null
        }));
    }
}
