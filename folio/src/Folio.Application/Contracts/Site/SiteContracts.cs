namespace Folio.Application.Contracts;

/// <summary>
/// What the site is called and what a crawler is told. Everything here used to require a deploy.
/// </summary>
public sealed record SiteSettingsDto(
    string SiteName, string? DefaultMetaTitle, string? DefaultMetaDescription,
    Guid? DefaultOgImageId, Guid? FaviconId,
    string Robots, bool IndexingEnabled, string? CanonicalHost, string TimeZone);

/// <summary>
/// A redirect the owner wrote. <c>HitCount</c> is here because the list exists to be pruned and
/// the rows nobody has followed are the ones worth removing.
/// </summary>
public sealed record RedirectDto(
    Guid Id, string FromPath, string ToPath, int StatusCode, DateTimeOffset CreatedAt, int HitCount);

public sealed record SpecPresetDto(
    Guid Id, string Name, string Kind, string Spec, DateTimeOffset CreatedAt);

public sealed record PageSummaryDto(
    Guid Id, string Slug, string Title, string Kind, string State, bool ShowInFooter, int Order);

public sealed record PageDto(
    Guid Id, string Slug, string Title, string Kind, string State,
    bool ShowInFooter, int Order, SeoDto Seo, IReadOnlyList<BlockDto> Blocks,
    // Every asset the blocks and the og:image point at, resolved once. See MediaRefDto.
    IReadOnlyList<MediaRefDto> Media);

public sealed record MediaCollectionDto(
    Guid Id, string Name, string Kind, Guid? WorkItemId, IReadOnlyList<Guid> MediaIds);
