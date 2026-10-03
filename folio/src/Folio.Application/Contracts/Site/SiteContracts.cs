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

/// <summary>
/// One page in a list. <c>ShowInHeader</c> and <c>ShowInFooter</c> are independent: a page can
/// sit in both, in either, or in neither and be reached by its address alone.
/// </summary>
public sealed record PageSummaryDto(
    Guid Id, string Slug, string Title, string Kind, string State, bool ShowInFooter, int Order,
    bool ShowInHeader,
    // The language the title is in: the portfolio's own, or the translation ?lang= asked for.
    string? Language = null);

public sealed record PageDto(
    Guid Id, string Slug, string Title, string Kind, string State,
    bool ShowInFooter, int Order, bool ShowInHeader, SeoDto Seo, IReadOnlyList<BlockDto> Blocks,
    // Every asset the blocks and the og:image point at, resolved once. See MediaRefDto.
    IReadOnlyList<MediaRefDto> Media,
    // The language the title and blocks are in; see PageSummaryDto.
    string? Language = null);

public sealed record MediaCollectionDto(
    Guid Id, string Name, string Kind, Guid? WorkItemId, IReadOnlyList<Guid> MediaIds);
