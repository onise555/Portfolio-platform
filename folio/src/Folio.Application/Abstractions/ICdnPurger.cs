namespace Folio.Application.Abstractions;

/// <summary>
/// SPEC 6's layer 3: the CDN's edge cache, purged by tag when the same event evicts the output
/// cache behind it.
///
/// <para>The two caches carry the same tags for the same content, and an event that evicts one
/// and not the other leaves the edge serving what the origin has already stopped serving - which
/// is the failure that hides behind "I cleared the cache". A port, because the CDN is somebody
/// else's service; ADR-25 applies, so with nothing configured a purge is a no-op and the site runs
/// on the origin's caches alone.</para>
/// </summary>
public interface ICdnPurger
{
    bool IsEnabled { get; }

    /// <summary>Purges everything at the edge carrying any of these tags. Never throws.</summary>
    Task PurgeTags(IReadOnlyCollection<string> tags, CancellationToken ct);
}
