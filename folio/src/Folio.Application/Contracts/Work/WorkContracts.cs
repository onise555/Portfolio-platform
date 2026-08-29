namespace Folio.Application.Contracts;

public sealed record SeoDto(string? MetaTitle, string? MetaDescription);

public sealed record WorkItemSummaryDto(
    Guid Id, string Kind, string Title, string Summary, string Slug,
    Guid? CoverImageId, string State, DateTimeOffset? PublishedAt,
    DateOnly Start, DateOnly? End);

public sealed record WorkItemDto(
    Guid Id, Guid PortfolioId, string Kind, string Title, string Summary, string Slug,
    Guid? CoverImageId, string State, DateTimeOffset? PublishedAt,
    DateOnly Start, DateOnly? End,
    SeoDto Seo,
    LayoutSpecDto? CustomLayout,
    IReadOnlyList<BlockDto> Blocks,
    IReadOnlyList<Guid> TagIds,
    // Software
    string? RepositoryUrl = null, string? LiveUrl = null, IReadOnlyList<Guid>? TechnologyIds = null,
    // Media
    Guid? VideoId = null, string? Duration = null, string? Role = null,
    // Design
    string? Discipline = null, IReadOnlyList<Guid>? GalleryIds = null,
    // Shared by media and design
    string? Client = null, IReadOnlyList<Guid>? ToolIds = null);
