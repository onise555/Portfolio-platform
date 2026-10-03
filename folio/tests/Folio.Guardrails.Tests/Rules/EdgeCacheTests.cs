using System.Net;
using System.Net.Http.Json;
using Folio.Api.Caching;
using Folio.Application.Abstractions;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Guardrails;

/// <summary>
/// SPEC 6's outer layers: a miss is remembered for a minute, and an eviction reaches the edge.
/// </summary>
public static class EdgeCacheTests
{
    public static async Task Run(FolioAppFactory shared)
    {
        await NegativeCache();
        await EvictionReachesTheEdge(shared);
    }

    /// <summary>
    /// On a harness of its own, because the shared one switches negative caching off: its outbox
    /// is off too, so the eviction that would clear a cached 404 never arrives there.
    ///
    /// <para>The store is replaced by one that counts, because the middleware marks nothing on a
    /// response it serves from memory - and the body's trace id, which a replayed response
    /// carries from the request that produced it, is the visible half of the same proof.</para>
    /// </summary>
    private static async Task NegativeCache()
    {
        Check.Section("Edge / a public 404 is remembered for a minute, against scanners");

        var store = new CountingStore();

        await using var app = new FolioAppFactory(
            new Dictionary<string, string> { ["OutputCache:NegativeSeconds"] = "60" },
            services => services.AddSingleton<IOutputCacheStore>(store));

        var visitor = app.CreateClient();
        const string miss = "/api/v1/public/portfolios/no-such-portfolio";

        var first = await visitor.GetAsync(miss);
        var firstTrace = await TraceOf(first);
        Check.True(first.StatusCode == HttpStatusCode.NotFound && store.Stored == 1,
            $"an unknown slug answers 404 and the miss is stored ({(int)first.StatusCode}, {store.Stored} stored)");

        var second = await visitor.GetAsync(miss);
        var secondTrace = await TraceOf(second);
        Check.True(second.StatusCode == HttpStatusCode.NotFound && store.Stored == 1 && store.Served == 1,
            store.Served == 1
                ? "the second is served from the store rather than stored again"
                : $"the second ran the handler again - a scanner pays a query per guess ({store.Stored} stored, {store.Served} served)");
        Check.True(firstTrace is not null && firstTrace == secondTrace,
            "and carries the first answer's trace id, which is how a replayed body can be told apart");

        await visitor.GetAsync("/api/v1/public/portfolios/no-such-portfolio/work/nothing");
        await visitor.GetAsync("/api/v1/public/portfolios/no-such-portfolio/work/nothing");
        Check.True(store.Stored == 2 && store.Served == 2,
            $"a miss on a case study route is remembered the same way ({store.Stored} stored, {store.Served} served)");

        var deep = await visitor.GetAsync("/api/v1/public/portfolios/no-such-portfolio/sitemap.xml");
        await visitor.GetAsync("/api/v1/public/portfolios/no-such-portfolio/sitemap.xml");
        Check.True(deep.StatusCode == HttpStatusCode.NotFound && store.Stored == 3 && store.Served == 3,
            $"and on a route that also caches its 200s, where the two policies are composed ({store.Stored} stored, {store.Served} served)");

        // Not a 200. The vocabulary answers with an ETag and wants to be asked each time; storing
        // its 200 for a minute here would be a second cache with no eviction of its own.
        var hit = await visitor.GetAsync("/api/v1/public/vocabulary");
        await visitor.GetAsync("/api/v1/public/vocabulary");
        Check.True(hit.IsSuccessStatusCode && store.Stored == 3,
            $"while a 200 on a route that caches by ETag is not stored by this policy ({store.Stored} stored)");

        // The eviction that publishing raises clears the miss: a slug that answered 404 a moment
        // before it was published answers from the handler the moment after.
        using (var scope = app.Services.CreateScope())
        {
            var eviction = scope.ServiceProvider.GetServices<IOutboxMessageHandler>()
                .OfType<PublishedContentCacheEviction>()
                .Single(h => h.EventType == nameof(Folio.Domain.Portfolios.PortfolioPublished));

            await eviction.Handle(new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(Folio.Domain.Portfolios.PortfolioPublished),
                Payload = "{}",
            }, CancellationToken.None);
        }

        Check.True(store.Evicted.Contains(PublishedContentCacheEviction.PublicContentTag),
            "the publish eviction drops the tag the misses were stored under");

        var afterPublish = await visitor.GetAsync(miss);
        var afterTrace = await TraceOf(afterPublish);
        Check.True(store.Stored == 4 && afterTrace != firstTrace,
            store.Stored == 4
                ? "so the next read asks the handler, and is remembered afresh"
                : "the remembered 404 outlived a publish - a page would be invisible for a minute after going up");
    }

    /// <summary>
    /// SPEC 6.1's last step: event → tag evict → Cloudflare purge-by-tag. The real eviction
    /// handler is run with a purger that records what it was asked, so the assertion is about
    /// the tags the two caches share rather than about Cloudflare.
    /// </summary>
    private static async Task EvictionReachesTheEdge(FolioAppFactory app)
    {
        Check.Section("Edge / an eviction purges the same tags at the CDN");

        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;

        var configured = services.GetRequiredService<ICdnPurger>();
        Check.True(!configured.IsEnabled,
            "with no zone and no token configured the real purger reports itself off, and the eviction still runs");

        var purger = new RecordingPurger();
        var eviction = new WorkItemPublishedCacheEviction(
            services.GetRequiredService<IOutputCacheStore>(),
            services.GetRequiredService<IFolioCache>(),
            services.GetRequiredService<FolioDbContext>(),
            purger,
            NullLogger<WorkItemPublishedCacheEviction>.Instance);

        await eviction.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(Folio.Domain.Work.WorkItemPublished),
            Payload = "{}",
        }, CancellationToken.None);

        Check.True(purger.Calls.Count == 1,
            $"one eviction makes one purge call (got {purger.Calls.Count})");
        Check.True(purger.Calls.Count == 1
                   && purger.Calls[0].SequenceEqual(new[] { PublishedContentCacheEviction.PublicContentTag }),
            purger.Calls.Count == 1
                ? $"carrying the tag the output cache was evicted by ({string.Join(", ", purger.Calls[0])})"
                : "so the tags could not be compared");
    }

    private static async Task<string?> TraceOf(HttpResponseMessage response)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            return problem.TryGetProperty("traceId", out var trace) ? trace.GetString() : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// An in-memory store that counts: how many responses were stored, how many reads found one,
    /// and which tags were evicted. Entries are kept until evicted; the minute is the policy's
    /// claim, not this store's.
    /// </summary>
    private sealed class CountingStore : IOutputCacheStore
    {
        private readonly Dictionary<string, (byte[] Value, string[] Tags)> _entries = new(StringComparer.Ordinal);
        private readonly object _gate = new();

        public int Stored { get; private set; }
        public int Served { get; private set; }
        public List<string> Evicted { get; } = new();

        public ValueTask EvictByTagAsync(string tag, CancellationToken ct)
        {
            lock (_gate)
            {
                Evicted.Add(tag);
                foreach (var key in _entries.Where(e => e.Value.Tags.Contains(tag)).Select(e => e.Key).ToList())
                    _entries.Remove(key);
            }

            return ValueTask.CompletedTask;
        }

        public ValueTask<byte[]?> GetAsync(string key, CancellationToken ct)
        {
            lock (_gate)
            {
                if (!_entries.TryGetValue(key, out var entry)) return ValueTask.FromResult<byte[]?>(null);
                Served++;
                return ValueTask.FromResult<byte[]?>(entry.Value);
            }
        }

        public ValueTask SetAsync(string key, byte[] value, string[]? tags, TimeSpan validFor, CancellationToken ct)
        {
            lock (_gate)
            {
                Stored++;
                _entries[key] = (value, tags ?? Array.Empty<string>());
            }

            return ValueTask.CompletedTask;
        }
    }

    private sealed class RecordingPurger : ICdnPurger
    {
        public List<IReadOnlyCollection<string>> Calls { get; } = new();

        public bool IsEnabled => true;

        public Task PurgeTags(IReadOnlyCollection<string> tags, CancellationToken ct)
        {
            Calls.Add(tags.ToList());
            return Task.CompletedTask;
        }
    }
}
