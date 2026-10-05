namespace Folio.Application.Common;

/// <summary>
/// The addresses the public site serves, and the only place the API decides how one is spelled.
///
/// <para>Every URL the API hands to a reader or a machine - the sitemap, the structured data,
/// llms.txt, a search hit, an assistant's citation, an IndexNow ping - is a page of the site, so
/// it is written the way the site routes it. A deployment shows one portfolio at its root, which
/// is why the portfolio's slug is not part of the path: the site's own <c>PORTFOLIO_SLUG</c> and
/// the canonical host say which portfolio it is.</para>
///
/// <para>These used to be <c>/p/{portfolio}/{piece}</c>, a shape the site never served; every
/// link the API wrote answered with a redirect at best. The site still answers that shape with a
/// permanent redirect, for the links already out there.</para>
/// </summary>
public static class PublicPaths
{
    public const string Home = "/";
    public const string WorkIndex = "/work";
    public const string About = "/about";
    public const string Contact = "/contact";
    public const string Cv = "/cv";
    public const string Threads = "/threads";

    public static string Work(string slug) => $"/work/{slug}";

    public static string Thread(string slug) => $"/threads/{slug}";

    /// <summary>An owner page sits at the root: <c>/method</c>, <c>/now</c>.</summary>
    public static string Page(string slug) => $"/{slug}";

    /// <summary>An absolute address under an origin, without a doubled or missing slash.</summary>
    public static string Absolute(string origin, string path) => origin.TrimEnd('/') + path;
}
