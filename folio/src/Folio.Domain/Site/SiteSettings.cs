using Folio.Domain.Common;

namespace Folio.Domain.Site;

public enum RobotsPolicy { Allow, Deny, Custom }

/// <summary>
/// The things about a site that are not content and are not design: what it is called, what a
/// search engine is told, and whether it should be indexed at all.
///
/// <para>Without this the owner cannot change the site's name, its favicon, or its default social
/// image without a deploy - which is the definition of a system that only its author can operate.
/// A systematic audit found the whole management layer missing; this is the first of it.</para>
///
/// <para><see cref="IndexingEnabled"/> is a kill switch and deliberately separate from
/// <see cref="Robots"/>. A policy describes intent to a crawler that may ignore it; the switch is
/// the owner deciding, in one place, that nothing is to be indexed - during a rebuild, after a
/// mistake, before a launch. Two ideas that read alike and are needed at different moments.</para>
/// </summary>
public sealed class SiteSettings : AggregateRoot<SiteSettingsId>
{
#pragma warning disable CS8618 // EF Core materialization
    private SiteSettings() { }
#pragma warning restore CS8618

    public const int MaxSiteName = 80;
    public const int MaxMetaTitle = 70;
    public const int MaxMetaDescription = 160;

    private SiteSettings(SiteSettingsId id, PortfolioId portfolioId, string siteName) : base(id)
    {
        PortfolioId = portfolioId;
        SiteName = siteName;
        Robots = RobotsPolicy.Allow;
        IndexingEnabled = true;
        TimeZone = "UTC";
        AssistantEnabled = true;
    }

    public PortfolioId PortfolioId { get; private set; }
    public string SiteName { get; private set; }

    /// <summary>
    /// Used when a page states no title of its own. Capped at seventy characters because that is
    /// where a search result stops showing it, and a title cut mid-word is worse than a short one.
    /// </summary>
    public string? DefaultMetaTitle { get; private set; }

    public string? DefaultMetaDescription { get; private set; }
    public MediaId? DefaultOgImage { get; private set; }
    public MediaId? Favicon { get; private set; }
    public RobotsPolicy Robots { get; private set; }

    /// <summary>The switch. False means nothing is indexed, whatever the policy says.</summary>
    public bool IndexingEnabled { get; private set; }

    /// <summary>The host the canonical link points at, when the site answers on more than one.</summary>
    public string? CanonicalHost { get; private set; }

    /// <summary>An IANA zone. Dates on the site are the owner's dates, not the server's.</summary>
    public string TimeZone { get; private set; }

    /// <summary>
    /// Whether visitors are offered the assistant. On by default, because it answers only from
    /// the published work; the owner who would rather be written to than have questions answered
    /// for them turns it off, and the site stops showing it.
    /// </summary>
    public bool AssistantEnabled { get; private set; }

    public Result SetAssistant(bool enabled)
    {
        AssistantEnabled = enabled;
        return Result.Ok();
    }

    public static Result<SiteSettings> Create(PortfolioId portfolioId, string siteName)
    {
        var check = ValidateName(siteName);
        if (check.IsFailure) return Result<SiteSettings>.Fail(check.Error);

        return Result<SiteSettings>.Ok(
            new SiteSettings(SiteSettingsId.New(), portfolioId, siteName.Trim()));
    }

    public Result Rename(string siteName)
    {
        var check = ValidateName(siteName);
        if (check.IsFailure) return check;

        SiteName = siteName.Trim();
        return Result.Ok();
    }

    public Result UpdateDefaults(
        string? metaTitle, string? metaDescription, MediaId? ogImage, MediaId? favicon)
    {
        if (metaTitle is not null && metaTitle.Trim().Length > MaxMetaTitle)
            return Result.Fail(new Error("site.meta_title",
                $"A default meta title is at most {MaxMetaTitle} chars."));
        if (metaDescription is not null && metaDescription.Trim().Length > MaxMetaDescription)
            return Result.Fail(new Error("site.meta_description",
                $"A default meta description is at most {MaxMetaDescription} chars."));

        DefaultMetaTitle = Clean(metaTitle);
        DefaultMetaDescription = Clean(metaDescription);
        DefaultOgImage = ogImage;
        Favicon = favicon;
        return Result.Ok();
    }

    public Result UpdateIndexing(RobotsPolicy robots, bool indexingEnabled, string? canonicalHost)
    {
        // A host, not a URL: a scheme or a path here would produce a canonical link that points
        // somewhere subtly different from the page it is on, which is worse than none.
        if (canonicalHost is { } host && host.Trim().Length > 0)
        {
            var trimmed = host.Trim();
            if (trimmed.Contains("://", StringComparison.Ordinal) || trimmed.Contains('/'))
                return Result.Fail(new Error("site.canonical_host",
                    "A canonical host is a hostname, without a scheme or a path."));
            if (trimmed.Length > 253)
                return Result.Fail(new Error("site.canonical_host", "A hostname is at most 253 chars."));

            // Catching only the scheme and the path let "my site" through, and a canonical link
            // to a host with a space in it is a broken tag on every page. A hostname is dotted
            // labels of letters, digits and hyphens, optionally with a port.
            if (!IsHostname(trimmed))
                return Result.Fail(new Error("site.canonical_host",
                    "A hostname is dotted labels of letters, digits and hyphens."));
        }

        Robots = robots;
        IndexingEnabled = indexingEnabled;
        CanonicalHost = Clean(canonicalHost);
        return Result.Ok();
    }

    public Result SetTimeZone(string timeZone)
    {
        if (string.IsNullOrWhiteSpace(timeZone) || timeZone.Trim().Length > 60)
            return Result.Fail(new Error("site.time_zone", "A time zone is required (max 60 chars)."));

        TimeZone = timeZone.Trim();
        return Result.Ok();
    }

    /// <summary>
    /// Dotted labels of letters, digits and hyphens, no label starting or ending in a hyphen,
    /// with an optional port. Deliberately not a URI parse: <c>Uri</c> accepts a great deal that
    /// is not a bare hostname, and accepting it here is what puts it in a canonical tag.
    /// </summary>
    private static bool IsHostname(string value)
    {
        var host = value;
        var colon = host.LastIndexOf(':');

        if (colon >= 0)
        {
            var port = host[(colon + 1)..];
            if (port.Length is 0 or > 5 || !port.All(char.IsAsciiDigit)) return false;

            host = host[..colon];
        }

        if (host.Length == 0) return false;

        foreach (var label in host.Split('.'))
        {
            if (label.Length is 0 or > 63) return false;
            if (label[0] == '-' || label[^1] == '-') return false;
            if (!label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return false;
        }

        return true;
    }

    private static Result ValidateName(string siteName) =>
        string.IsNullOrWhiteSpace(siteName) || siteName.Trim().Length > MaxSiteName
            ? Result.Fail(new Error("site.name", $"A site name is required (max {MaxSiteName} chars)."))
            : Result.Ok();

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
