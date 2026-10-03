using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Guardrails;

/// <summary>Stands in for GitHub: one repository answers, every other address is unreachable.</summary>
public sealed class ScriptedRepositoryReader : IRepositoryReader
{
    public bool Supports(WebUrl repository) =>
        Uri.TryCreate(repository.Value, UriKind.Absolute, out var uri) && uri.Host.EndsWith("github.com", StringComparison.OrdinalIgnoreCase);

    public Task<RepositorySnapshot?> Read(WebUrl repository, CancellationToken ct) =>
        Task.FromResult(repository.Value.EndsWith("/onise/subtitle-memory", StringComparison.Ordinal)
            ? new RepositorySnapshot("subtitle-memory", "A shared translation memory for subtitles.",
                "# Subtitle memory\n\nA shared translation memory for subtitles.\n", null,
                new Dictionary<string, long> { ["C#"] = 5_000, ["TypeScript"] = 1_000 }, Array.Empty<string>(), 7, 1,
                new DateTimeOffset(2026, 1, 15, 0, 0, 0, TimeSpan.Zero))
            : null);
}
