using Folio.Domain.Sharing;

namespace Folio.Domain.Feedbacks;

/// <summary>
/// Where a piece of feedback came from, to the same rule as a visit (SPEC §4.4): a country as
/// two letters from the edge, a referrer reduced to its host, and the page on this site the
/// form was on. Nothing that names the person - no address, no agent - and every part optional,
/// because a form posted straight to the API carries none of it.
/// </summary>
public sealed record FeedbackOrigin(string? Country, string? ReferrerHost, string? Page)
{
    public const int MaxPage = 200;

    public static readonly FeedbackOrigin Unknown = new(null, null, null);

    /// <summary>
    /// From the two headers the edge and the browser send. <paramref name="referer"/> is read
    /// twice: its host becomes the referrer when it is another site, and its path becomes the
    /// page when it is this one - a form on /work/signal-loss says so.
    /// </summary>
    public static FeedbackOrigin From(string? country, string? referer, string? ownHost = null)
    {
        var host = ShareLinkView.NormaliseReferrer(referer);
        string? page = null;
        if (host is not null && ownHost is not null && string.Equals(host, ownHost.ToLowerInvariant(), StringComparison.Ordinal)
            && Uri.TryCreate(referer!.Trim(), UriKind.Absolute, out var uri))
        {
            page = uri.AbsolutePath;
            if (page.Length > MaxPage) page = page[..MaxPage];
            host = null;
        }

        return new FeedbackOrigin(ShareLinkView.NormaliseCountry(country), host, page);
    }

    public bool IsUnknown => Country is null && ReferrerHost is null && Page is null;
}
