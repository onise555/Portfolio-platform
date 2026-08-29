namespace Folio.Application.Contracts;

public sealed record SiteMapEntryDto(string Path, DateTimeOffset? LastModified, string ChangeFrequency, string Priority);

public sealed record SiteMapDto(IReadOnlyList<SiteMapEntryDto> Entries);

/// <summary>
/// A plain-text digest for AI crawlers and agents (llms.txt). Recruiters increasingly reach a
/// candidate through an assistant, so the site is written to be quotable by one.
/// </summary>
public sealed record LlmsTxtDto(string Content);
