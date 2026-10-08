namespace Folio.Application.Contracts;

/// <summary>
/// What the site is called and what a crawler is told. Everything here used to require a deploy.
/// </summary>
public sealed record SiteSettingsDto(
    string SiteName, string? DefaultMetaTitle, string? DefaultMetaDescription,
    Guid? DefaultOgImageId, Guid? FaviconId,
    string Robots, bool IndexingEnabled, string? CanonicalHost, string TimeZone,
    bool AssistantEnabled = true);

/// <summary>
/// What the public site reads of the site settings: its name and default head, the favicon,
/// the robots policy and the indexing switch, the canonical host, and whether visitors are
/// offered the assistant. Stored since the settings existed; nothing public could read them, so a
/// favicon chosen in the admin never reached a tab and "do not index" was honoured by nobody.
/// The time zone is the owner's and stays out.
/// <para><c>TurnstileSiteKey</c> is the human check's public key, present only when the check is
/// on: the two public forms render the challenge with it, and without it a configured check
/// refused every message and CV request the site sent.</para>
/// </summary>
public sealed record PublicSiteDto(
    string SiteName, string? DefaultMetaTitle, string? DefaultMetaDescription,
    string Robots, bool IndexingEnabled, string? CanonicalHost, bool AssistantEnabled,
    MediaRefDto? Favicon, MediaRefDto? DefaultOgImage,
    string? TurnstileSiteKey = null,
    // Whether asking for the CV by email can work here: true only while this server has email
    // configured. The CV form hides itself when false, rather than taking an address and
    // answering cv.no_email_channel after the visitor has typed it.
    bool CvByEmail = false,
    // The owner's IANA time zone (the site settings' own), so the header can show their local
    // time; null when the site has no settings yet. The settings once kept it back as the
    // owner's alone - showing it is now the owner's choice of what the site says.
    string? TimeZone = null);

/// <summary>
/// A redirect the owner wrote. <c>HitCount</c> is here because the list exists to be pruned and
/// the rows nobody has followed are the ones worth removing.
/// </summary>
public sealed record RedirectDto(
    Guid Id, string FromPath, string ToPath, int StatusCode, DateTimeOffset CreatedAt, int HitCount);

/// <summary>
/// A redirect the system wrote when a slug changed, beside the ones the owner wrote. Read-only:
/// it exists so an old address keeps working, it is rewritten when the slug moves again, and
/// editing it by hand would let the owner point a piece's old address at something else entirely.
/// <c>Kind</c> is Portfolio or WorkItem; the paths are site paths for a piece and the bare slugs
/// for the portfolio, which has no path of its own on a one-portfolio site.
/// </summary>
public sealed record SystemRedirectDto(string Kind, string FromPath, string ToPath, DateTimeOffset CreatedAt);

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
    string? Language = null,
    // Every language the page has a translation in - its hreflang alternates.
    IReadOnlyList<string>? Translations = null);

public sealed record MediaCollectionDto(
    Guid Id, string Name, string Kind, Guid? WorkItemId, IReadOnlyList<Guid> MediaIds);
