using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Abstractions;

public interface IMediaUploadRepository
{
    Task<MediaUpload?> GetById(MediaUploadId id, CancellationToken ct);

    /// <summary>Uploads begun before the cutoff and never completed - what the sweeper discards.</summary>
    Task<IReadOnlyList<MediaUpload>> ListStartedBefore(DateTimeOffset cutoff, CancellationToken ct);

    void Add(MediaUpload upload);
    void Remove(MediaUpload upload);
}
