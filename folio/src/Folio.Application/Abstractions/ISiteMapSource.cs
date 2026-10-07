namespace Folio.Application.Abstractions;

/// <summary>One row of a sitemap: the address, when it last changed, and what language it is in.</summary>
public sealed record SiteMapItem(
    string Slug,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt,
    string PrimaryLanguage,
    IReadOnlyList<string> Translations);

/// <summary>An owner page or a throughline: where it is and when it last changed.</summary>
public sealed record SiteMapLink(string Slug, DateTimeOffset UpdatedAt);

/// <summary>
/// A published portfolio, its published work, and the published pages and throughlines beside
/// it, as a sitemap needs them.
/// </summary>
public sealed record SiteMapPage(
    string Slug,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<SiteMapItem> Items,
    IReadOnlyList<SiteMapLink>? Pages = null,
    IReadOnlyList<SiteMapLink>? Threads = null);

/// <summary>
/// Everything a sitemap needs, in one read per table.
///
/// <para>This replaced a handler that made four queries for a route budgeted at two. It loaded
/// the portfolio aggregate, then every published work item as a full aggregate - parsing
/// BlocksJson and FacetsJson for each of them - and then read both tables a second time purely
/// to fetch the two <c>UpdatedAtUtc</c> shadow columns. The budget test did not catch it because
/// by the time it ran, the route was being answered from the output cache and reported zero
/// queries, which passes every budget there is.</para>
///
/// <para>Projected reads instead, one per table: the portfolio, its items, its pages and its
/// throughlines. Nothing is materialised that the sitemap does not print, which for a portfolio
/// with a hundred case studies is the difference between parsing a hundred content documents and
/// reading a hundred slugs.</para>
/// </summary>
public interface ISiteMapSource
{
    /// <summary>Null when the portfolio does not exist or is not published.</summary>
    Task<SiteMapPage?> ForSlug(string portfolioSlug, CancellationToken ct);
}
