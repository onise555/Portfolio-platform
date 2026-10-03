using Folio.Application.Abstractions;

namespace Folio.Infrastructure.Search;

/// <summary>The provider an unconfigured deployment has: it says so, and search stays SQL.</summary>
public sealed class NoEmbeddingProvider : IEmbeddingProvider
{
    public bool IsAvailable => false;

    public Task<IReadOnlyList<float[]>> Embed(IReadOnlyList<string> texts, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<float[]>>(Array.Empty<float[]>());
}
