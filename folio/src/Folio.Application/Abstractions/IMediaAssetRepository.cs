using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Abstractions;

public interface IMediaAssetRepository
{
    Task<MediaAsset?> GetById(MediaId id, CancellationToken ct);

    /// <summary>Every asset behind the ids, for the public responses' resolved media lists.</summary>
    Task<IReadOnlyList<MediaAsset>> GetByIds(IReadOnlyList<MediaId> ids, CancellationToken ct);

    /// <summary>Owner-scoped: a library listing must never cross accounts.</summary>
    Task<Page<MediaAsset>> List(UserId ownerId, MediaKind? kind, PageRequest page, CancellationToken ct);

    void Add(MediaAsset asset);
    void Remove(MediaAsset asset);
}
