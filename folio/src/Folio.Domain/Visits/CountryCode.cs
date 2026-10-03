namespace Folio.Domain.Visits;

/// <summary>
/// Where a visit came from, as the two letters the edge already knows.
///
/// <para>SPEC 4.1: the country comes from the <c>CF-IPCountry</c> header and the address it was
/// derived from is never stored. This type is the whole of that rule - it accepts exactly two
/// letters and nothing that could carry more, so an address cannot arrive here by mistake or by
/// a change of header.</para>
///
/// <para>Cloudflare answers <c>XX</c> when it cannot tell and <c>T1</c> for the Tor network.
/// Neither is a country, and the second would single out exactly the visitors who asked not to
/// be singled out, so both read as unknown.</para>
/// </summary>
public static class CountryCode
{
    public const int Length = 2;

    /// <summary>Null when the header is missing, malformed, or one of the two non-countries.</summary>
    public static string? Parse(string? header)
    {
        if (header is null) return null;

        var value = header.Trim().ToUpperInvariant();

        if (value.Length != Length) return null;
        if (value[0] is < 'A' or > 'Z' || value[1] is < 'A' or > 'Z') return null;
        if (value is "XX" or "T1") return null;

        return value;
    }
}

/// <summary>
/// Where a visit was referred from, reduced to the host.
///
/// <para>A full referrer carries the path the visitor came from and, often, their query string -
/// a search term, a message id, a profile slug. The host answers the only question the owner
/// has ("LinkedIn or a search engine?") and nothing else, so only the host survives.</para>
/// </summary>
public static class ReferrerHost
{
    /// <summary>The longest a DNS name can be. Anything longer is not a host.</summary>
    public const int MaxLength = 253;

    /// <summary>
    /// Null when there was no referrer, when it is not an absolute http(s) address, or when it
    /// is longer than a host can be. Lower-cased, because a host is case-insensitive and two
    /// spellings of one site would otherwise count as two sources.
    /// </summary>
    public static string? FromReferer(string? referer)
    {
        if (string.IsNullOrWhiteSpace(referer)) return null;

        if (!Uri.TryCreate(referer.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme is not ("http" or "https")) return null;

        var host = uri.Host.ToLowerInvariant();
        return host.Length is 0 or > MaxLength ? null : host;
    }
}
