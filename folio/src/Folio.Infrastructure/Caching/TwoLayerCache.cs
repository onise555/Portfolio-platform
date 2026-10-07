using System.Collections.Concurrent;
using System.Text.Json;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Caching;

public sealed class CacheOptions
{
    /// <summary>Empty means no L2. The cache then runs on L1 alone, which is a supported mode.</summary>
    public string RedisConnection { get; set; } = string.Empty;

    /// <summary>SPEC 6 gives layer 5 an hour.</summary>
    public TimeSpan Ttl { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// L1 is deliberately shorter than L2. A single instance may hold a stale copy for a minute
    /// after another instance invalidated it; making that window small is cheaper than making it
    /// zero, which would need a pub/sub invalidation channel for very little gain at one instance.
    /// </summary>
    public TimeSpan LocalTtl { get; set; } = TimeSpan.FromMinutes(1);

    public bool IsDistributed => !string.IsNullOrWhiteSpace(RedisConnection);
}

/// <summary>
/// SPEC 6 layer 5: an in-memory L1 in front of a Redis L2, with stampede protection.
///
/// <para>The behaviour that matters is in SPEC 9's degradation matrix: <b>Redis fails → L1
/// in-memory cache, the site works</b>. So every L2 operation is wrapped, a failure is logged
/// once and swallowed, and the caller gets an answer from L1 or from the factory. A cache that
/// takes the site down when it is unavailable is worse than no cache at all.</para>
///
/// <para>Stampede protection is a per-key semaphore. Without it, a popular key expiring under
/// load sends every concurrent request to the database at once - the moment a cache is most
/// needed is exactly the moment it stops helping.</para>
/// </summary>
public sealed class TwoLayerCache : IFolioCache
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    private readonly IMemoryCache _local;
    private readonly IDistributedCache? _distributed;
    private readonly IOptions<CacheOptions> _options;
    private readonly ILogger<TwoLayerCache> _logger;

    private int _distributedFailures;

    public TwoLayerCache(
        IMemoryCache local, IOptions<CacheOptions> options, ILogger<TwoLayerCache> logger,
        IDistributedCache? distributed = null)
    {
        _local = local;
        _options = options;
        _logger = logger;
        _distributed = distributed;
    }

    public async Task<T?> GetOrCreate<T>(
        string key, Func<CancellationToken, Task<T>> factory, CancellationToken ct)
        where T : class
    {
        if (_local.TryGetValue(key, out T? hit) && hit is not null)
        {
            FolioMetrics.RecordCacheHit("local");
            return hit;
        }

        var fromL2 = await ReadDistributed<T>(key, ct);
        if (fromL2 is not null)
        {
            _local.Set(key, fromL2, _options.Value.LocalTtl);

            // Tagged by which layer answered, because the two mean different things: L1 hits are
            // free, L2 hits cost a network round trip, and a ratio that merges them cannot show
            // an instance whose local cache is being evicted too eagerly.
            FolioMetrics.RecordCacheHit("distributed");
            return fromL2;
        }

        FolioMetrics.RecordCacheMiss();

        // One caller builds the value; the rest wait and then take it from L1. The alternative
        // is every concurrent request hitting the database the moment a hot key expires.
        var gate = Locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);

        try
        {
            if (_local.TryGetValue(key, out T? raced) && raced is not null) return raced;

            var value = await factory(ct);
            if (value is null) return null;

            _local.Set(key, value, _options.Value.LocalTtl);
            await WriteDistributed(key, value, ct);

            return value;
        }
        finally
        {
            gate.Release();

            // Dropped once nobody is waiting, so a long-running process does not accumulate a
            // semaphore per key it has ever seen.
            if (gate.CurrentCount == 1) Locks.TryRemove(key, out _);
        }
    }

    public async Task Evict(string key, CancellationToken ct)
    {
        _local.Remove(key);

        if (_distributed is null) return;

        try
        {
            await _distributed.RemoveAsync(key, ct);
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            // An eviction that could not reach L2 is the one failure worth noticing: the entry
            // will serve stale until its own TTL runs out.
            _logger.LogWarning(ex, "Could not evict {Key} from the distributed cache.", key);
        }
    }

    private async Task<T?> ReadDistributed<T>(string key, CancellationToken ct) where T : class
    {
        if (_distributed is null) return null;

        try
        {
            var bytes = await _distributed.GetAsync(key, ct);
            if (bytes is null || bytes.Length == 0) return null;

            _distributedFailures = 0;
            return JsonSerializer.Deserialize<T>(bytes);
        }
        catch (JsonException ex)
        {
            // A value written by an older shape of the type. Dropped rather than thrown: the
            // factory will produce a current one, and a deploy should not be a cache outage.
            _logger.LogWarning(ex, "Discarded an unreadable cache entry for {Key}.", key);
            return null;
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            Degrade(ex);
            return null;
        }
    }

    private async Task WriteDistributed<T>(string key, T value, CancellationToken ct)
    {
        if (_distributed is null) return;

        try
        {
            await _distributed.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(value),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = _options.Value.Ttl },
                ct);

            _distributedFailures = 0;
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            Degrade(ex);
        }
    }

    /// <summary>
    /// Logs the first failure loudly and the rest quietly. A Redis outage that filled the log at
    /// request rate would bury everything else that happened during it.
    /// </summary>
    private void Degrade(Exception ex)
    {
        if (Interlocked.Increment(ref _distributedFailures) == 1)
            _logger.LogWarning(ex,
                "The distributed cache is unavailable; serving from the in-memory layer.");
    }

    private static bool IsCacheFailure(Exception ex) =>
        ex is not OperationCanceledException
        && ex is InvalidOperationException or TimeoutException or IOException
            or StackExchange.Redis.RedisException or ObjectDisposedException;
}
