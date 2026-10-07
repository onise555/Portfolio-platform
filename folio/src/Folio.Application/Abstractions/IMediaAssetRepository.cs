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
    /// <summary>
    /// A page of the owner's library. <paramref name="text"/> narrows it to assets whose title,
    /// original file name, alt text or storage key contains the words - a library of three
    /// hundred stills is found by name, not scrolled.
    /// </summary>
    Task<Page<MediaAsset>> List(UserId ownerId, MediaKind? kind, PageRequest page, CancellationToken ct, string? text = null);

    void Add(MediaAsset asset);
    void Remove(MediaAsset asset);
}
