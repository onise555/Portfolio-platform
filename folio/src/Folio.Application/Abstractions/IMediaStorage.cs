using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>
/// Where uploaded bytes live. Behind a port because the answer changes with deployment — local
/// disk today, object storage later — while the domain only ever holds a storage key.
/// </summary>
public interface IMediaStorage
{
    Task<Result<StoredFile>> Save(Stream content, string fileName, CancellationToken ct);

    Task<Stream?> Open(string storageKey, CancellationToken ct);

    Task Delete(string storageKey, CancellationToken ct);
}

public sealed record StoredFile(string StorageKey, string ContentType, long Length, int? Width, int? Height);
