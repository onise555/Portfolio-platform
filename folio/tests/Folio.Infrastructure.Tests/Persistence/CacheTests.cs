using Folio.Infrastructure.Caching;
using Folio.TestKit;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The two-layer cache, and the row of SPEC 9's degradation matrix that says
/// <b>Redis fails → in-memory cache, the site works</b>.
///
/// <para>That row is the only reason this class is worth testing directly. A cache that returns
/// values is easy; a cache that keeps returning them while its second layer is throwing on every
/// call is the thing that decides whether a Redis outage is an incident or a log line.</para>
/// </summary>
public static class CacheTests
{
    private sealed record Payload(string Value);

    /// <summary>A second layer that is simply not there, as it is when no Redis is configured.</summary>
    private sealed class NoDistributedCache : IDistributedCache
    {
        public byte[]? Get(string key) => null;
        public Task<byte[]?> GetAsync(string key, CancellationToken ct = default) => Task.FromResult<byte[]?>(null);
        public void Refresh(string key) { }
        public Task RefreshAsync(string key, CancellationToken ct = default) => Task.CompletedTask;
        public void Remove(string key) { }
        public Task RemoveAsync(string key, CancellationToken ct = default) => Task.CompletedTask;
        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) { }
        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    /// <summary>A second layer that is present and broken, which is the interesting case.</summary>
    private sealed class BrokenDistributedCache : IDistributedCache
    {
        public int Attempts { get; private set; }

        private Task Fail()
        {
            Attempts++;
            throw new TimeoutException("Redis is not answering.");
        }

        public byte[]? Get(string key) => throw new TimeoutException();
        public Task<byte[]?> GetAsync(string key, CancellationToken ct = default) => Fail().ContinueWith(_ => (byte[]?)null, ct);
        public void Refresh(string key) { }
        public Task RefreshAsync(string key, CancellationToken ct = default) => Task.CompletedTask;
        public void Remove(string key) { }
        public Task RemoveAsync(string key, CancellationToken ct = default) => Fail();
        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) { }
        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken ct = default)
            => Fail();
    }

    public static async Task Run()
    {
        Check.Section("Cache / read-through and stampede protection");

        var options = Options.Create(new CacheOptions
        {
            Ttl = TimeSpan.FromMinutes(10),
            LocalTtl = TimeSpan.FromMinutes(5),
        });

        var built = 0;

        var cache = new TwoLayerCache(
            new MemoryCache(new MemoryCacheOptions()), options,
            NullLogger<TwoLayerCache>.Instance, new NoDistributedCache());

        Task<Payload> Factory(CancellationToken _)
        {
            Interlocked.Increment(ref built);
            return Task.FromResult(new Payload("built"));
        }

        var first = await cache.GetOrCreate("key", Factory, default);
        Check.True(first?.Value == "built", "the factory runs on a miss");
        Check.True(built == 1, "once");

        var second = await cache.GetOrCreate("key", Factory, default);
        Check.True(second?.Value == "built", "a hit returns the same value");
        Check.True(built == 1, "without running the factory again");

        // The moment a cache is most needed is when a hot key expires under load. Without a
        // per-key gate, every concurrent caller goes to the database at once.
        built = 0;
        var slowCalls = 0;

        async Task<Payload> Slow(CancellationToken ct)
        {
            Interlocked.Increment(ref slowCalls);
            await Task.Delay(50, ct);
            return new Payload("slow");
        }

        var racers = Enumerable.Range(0, 20)
            .Select(_ => cache.GetOrCreate("hot", Slow, default))
            .ToArray();

        await Task.WhenAll(racers);

        Check.True(slowCalls == 1,
            $"twenty concurrent callers ran the factory once, not twenty times (got {slowCalls})");
        Check.True(racers.All(r => r.Result?.Value == "slow"), "and all of them got the value");

        Check.Section("Cache / Redis fails, the site works");

        var broken = new BrokenDistributedCache();
        var degraded = new TwoLayerCache(
            new MemoryCache(new MemoryCacheOptions()), options,
            NullLogger<TwoLayerCache>.Instance, broken);

        var throughOutage = await degraded.GetOrCreate("key", Factory, default);
        Check.True(throughOutage?.Value == "built",
            "a value is still produced while the distributed cache is throwing");
        Check.True(broken.Attempts > 0, "and the distributed cache really was attempted");

        // The whole point: the local layer keeps working, so a Redis outage costs cache misses
        // against the second layer rather than an error page.
        var fromLocal = await degraded.GetOrCreate<Payload>("key",
            _ => throw new InvalidOperationException(
                "the factory must not run - the value is in the local layer"),
            default);

        Check.True(fromLocal?.Value == "built", "and the local layer serves the next read");

        // Eviction has to survive the outage too, or a failed evict would throw into a caller
        // that was only trying to publish something.
        await degraded.Evict("key", default);

        var afterEvict = await degraded.GetOrCreate("key", _ => Task.FromResult(new Payload("rebuilt")), default);
        Check.True(afterEvict?.Value == "rebuilt",
            "evicting works through the outage, and the next read rebuilds");

        Check.Section("Cache / eviction");

        var evicting = new TwoLayerCache(
            new MemoryCache(new MemoryCacheOptions()), options,
            NullLogger<TwoLayerCache>.Instance, new NoDistributedCache());

        await evicting.GetOrCreate("gone", _ => Task.FromResult(new Payload("first")), default);
        await evicting.Evict("gone", default);

        var rebuilt = await evicting.GetOrCreate("gone", _ => Task.FromResult(new Payload("second")), default);
        Check.True(rebuilt?.Value == "second", "an evicted key is rebuilt rather than served stale");

        // A factory returning null must not be cached as a value: caching "not found" is how a
        // portfolio stays invisible for an hour after it was published.
        var missing = await evicting.GetOrCreate<Payload>("absent", _ => Task.FromResult<Payload>(null!), default);
        Check.True(missing is null, "a null result is passed through");

        var later = await evicting.GetOrCreate("absent", _ => Task.FromResult(new Payload("now here")), default);
        Check.True(later?.Value == "now here", "and is not remembered, so the next read sees the real value");
    }
}
