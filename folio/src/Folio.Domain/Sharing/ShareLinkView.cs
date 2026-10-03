using Folio.Domain.Common;

namespace Folio.Domain.Sharing;

/// <summary>
/// One opening of a targeted link, or of one piece reached through it: when, from which
/// country, under which lens, from which site - and never from which address.
///
/// <para>SPEC §4.4 draws the line this row sits on. A share link is the one place a visitor's
/// identity is legitimate, because the owner chose who to send it to; so the row may say "the
/// link for Studio X was opened from Germany, from LinkedIn, and the recipient read Lantern Run"
/// and the owner learns something true. It still holds no IP, no user agent and no fingerprint:
/// the country comes from the edge's own header (<c>CF-IPCountry</c>) and the referrer is cut
/// down to its host, so a leak of this table would say where a link was read and nothing about
/// who read it. UI-PLAN §6.13 asked for exactly this list.</para>
/// </summary>
public sealed class ShareLinkView
{
    public const int MaxReferrerHost = 253;
    public const int MaxWorkSlug = 80;

    private ShareLinkView() { }

    public ShareLinkView(
        ShareLinkId shareLinkId, PortfolioId portfolioId, DateTimeOffset openedAt, AudienceLens lens,
        string? country, string? referrer, string? workSlug = null)
    {
        Id = Guid.NewGuid();
        ShareLinkId = shareLinkId;
        PortfolioId = portfolioId;
        OpenedAt = openedAt;
        Lens = lens;
        Country = NormaliseCountry(country);
        ReferrerHost = NormaliseReferrer(referrer);
        var slug = workSlug?.Trim();
        WorkSlug = string.IsNullOrEmpty(slug) ? null : slug[..Math.Min(slug.Length, MaxWorkSlug)];
    }

    public Guid Id { get; private set; }
    public ShareLinkId ShareLinkId { get; private set; }
    public PortfolioId PortfolioId { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }

    /// <summary>The lens the link carried at the moment it was opened; it can be re-aimed later.</summary>
    public AudienceLens Lens { get; private set; }

    /// <summary>ISO 3166-1 alpha-2, upper case, or null when the edge did not say.</summary>
    public string? Country { get; private set; }

    /// <summary>The referring site's host alone - "linkedin.com", never the path it came from.</summary>
    public string? ReferrerHost { get; private set; }

    /// <summary>The piece that was read through the link; null when it is the link itself.</summary>
    public string? WorkSlug { get; private set; }

    /// <summary>
    /// Two letters or nothing. Cloudflare sends "XX" for unknown and "T1" for Tor; both are kept,
    /// because they are what the edge said and the owner can read them. Anything that is not two
    /// letters or digits is not a country code and is dropped rather than stored as a free string.
    /// </summary>
    public static string? NormaliseCountry(string? raw)
    {
        if (raw is null) return null;
        var value = raw.Trim().ToUpperInvariant();
        return value.Length == 2 && value.All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9')) ? value : null;
    }

    /// <summary>
    /// The host of a Referer, lower case, or null when there was none or it did not parse. A
    /// referrer is a URL the browser chose to send; the path on it can carry a search query or a
    /// mail id, so only the host is kept.
    /// </summary>
    public static string? NormaliseReferrer(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        var host = uri.Host.ToLowerInvariant();
        if (host.Length == 0) return null;
        return host.Length <= MaxReferrerHost ? host : host[..MaxReferrerHost];
    }
}
