namespace Folio.Application.Contracts;

/// <summary>
/// A piece of work drafted from a repository (SPEC §3.5). The owner corrects it and confirms;
/// nothing is created until then. Technologies are named, because the host names languages and
/// the taxonomy may not have them yet; confirm resolves the names and creates the rest.
/// </summary>
public sealed record RepositoryDraftDto(
    string Title, string Slug, string Summary, DateOnly Start,
    string RepositoryUrl, string? LiveUrl,
    IReadOnlyList<string> Technologies,
    // The README as the first block, Markdown as written; empty when the repository has none.
    string? Body,
    int Stars, int Forks, DateTimeOffset? PushedAt,
    IReadOnlyList<string> Warnings);

public sealed record RepositoryImportResultDto(Guid WorkItemId, string Slug, int Technologies, int TechnologiesCreated, int Blocks);
