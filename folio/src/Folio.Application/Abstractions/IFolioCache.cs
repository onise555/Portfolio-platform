namespace Folio.Application.Abstractions;

/// <summary>
/// The read-through cache SPEC 6 calls layer 5.
///
/// <para>A port rather than a direct dependency on a cache library, so the degradation SPEC 9
/// requires - Redis fails, the site keeps working on the in-memory layer - is a property of the
/// implementation rather than something every caller has to remember to handle.</para>
/// </summary>
public interface IFolioCache
{
    /// <summary>
    /// The cached value, or what <paramref name="factory"/> produces. Only one caller per key
    /// runs the factory at a time: a hot key expiring under load must not send every concurrent
    /// request to the database.
    /// </summary>
    Task<T?> GetOrCreate<T>(string key, Func<CancellationToken, Task<T>> factory, CancellationToken ct)
        where T : class;

    Task Evict(string key, CancellationToken ct);
}
