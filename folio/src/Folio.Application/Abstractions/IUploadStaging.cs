namespace Folio.Application.Abstractions;

/// <summary>
/// Where the parts of a chunked upload wait until the whole is assembled. Behind a port for the
/// same reason the media storage is: local disk today, object storage later.
/// </summary>
public interface IUploadStaging
{
    Task SavePart(Guid uploadId, int index, Stream content, CancellationToken ct);

    /// <summary>The parts in order as one readable stream; the caller disposes it.</summary>
    Task<Stream> Assemble(Guid uploadId, int partCount, CancellationToken ct);

    /// <summary>Removes every part. Safe when there is nothing to remove.</summary>
    Task Discard(Guid uploadId, CancellationToken ct);
}
