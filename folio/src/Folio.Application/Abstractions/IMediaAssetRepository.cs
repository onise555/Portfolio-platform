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

    /// <summary>
    /// What the owner's library weighs: each asset's id, kind and size and nothing else - the
    /// library's counts and the room left in it, without reading a single row whole.
    /// </summary>
    Task<IReadOnlyList<MediaWeight>> Weigh(UserId ownerId, CancellationToken ct);

    /// <summary>
    /// When each asset came into the library - the row's own creation stamp, which the library's
    /// facts line reads ("uploaded 28 Sep"). An id without one is left out.
    /// </summary>
    Task<IReadOnlyDictionary<MediaId, DateTimeOffset>> UploadedAt(IReadOnlyCollection<MediaId> ids, CancellationToken ct);

    void Add(MediaAsset asset);
    void Remove(MediaAsset asset);
}

/// <param name="Bytes">The stored file's size; 0 for an asset registered without one.</param>
public sealed record MediaWeight(MediaId Id, MediaKind Kind, long Bytes);
