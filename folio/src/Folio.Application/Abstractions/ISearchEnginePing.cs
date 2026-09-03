namespace Folio.Application.Abstractions;

/// <summary>
/// Tells search engines that a URL has changed, so they re-crawl it now rather than whenever they
/// were next going to.
///
/// <para>BUILD-PLAN U6. A sitemap says what exists; it does not say what just changed, and a
/// crawler decides for itself how often to look. For a portfolio that is the difference between a
/// case study being findable the day it goes up and a fortnight later - which matters most for
/// exactly the work that was published in a hurry because somebody asked for it.</para>
///
/// <para>A port because it is an outbound call to somebody else's service: it fails, it is slow,
/// it is unavailable, and none of those may take a publish down with them.</para>
/// </summary>
public interface ISearchEnginePing
{
    /// <summary>
    /// Announces one URL. Never throws: a publish that succeeded must not be reported as failed
    /// because an optional courtesy to a search engine did not go through.
    /// </summary>
    Task Announce(string url, CancellationToken ct);
}
