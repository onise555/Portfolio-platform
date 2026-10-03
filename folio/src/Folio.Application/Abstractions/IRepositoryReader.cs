using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>What a code host says about a repository: enough to draft a piece of work from.</summary>
public sealed record RepositorySnapshot(
    string Name, string? Description, string? Readme, string? Homepage,
    IReadOnlyDictionary<string, long> Languages, IReadOnlyList<string> Topics,
    int Stars, int Forks, DateTimeOffset? PushedAt);

/// <summary>
/// Reads a repository from its host (SPEC §3.5: README and languages → summary and tech stack).
/// Null when the host is not one this system reads, the repository is not there, or the host did
/// not answer; the use case names which.
/// </summary>
public interface IRepositoryReader
{
    bool Supports(WebUrl repository);

    Task<RepositorySnapshot?> Read(WebUrl repository, CancellationToken ct);
}
