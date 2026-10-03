using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Primitives;

namespace Folio.Api.Caching;

/// <summary>
/// SPEC 6.2: 404s on the public routes are cached for a minute, against scanners.
///
/// <para>A scanner walks a dictionary of slugs, and every miss used to cost a query. This stores
/// only the miss: a public GET that answers 404 is kept for <see cref="Ttl"/> and served from
/// memory while the dictionary is still being walked. A 200 is not stored here at all - the
/// routes that cache their success already say so with their own policy, and the rest answer
/// with an ETag and want to be asked each time. So the policy enables lookups on every public
/// read and allows storage only after the fact, when the status is known to be 404.</para>
///
/// <para>Tagged like published content, so the same events that evict a stale page evict a
/// stale miss: a slug that answered 404 a moment before it was published must answer 200 the
/// moment after, not a minute later. The shared harness switches the outbox off and so sets the
/// length to zero; <c>NegativeCacheTests</c> proves it on a harness of its own.</para>
/// </summary>
public sealed class NegativeCachePolicy : IOutputCachePolicy
{
    public const string PolicyName = "public-not-found";

    private const string ComposedKey = "folio.negative-cache.composed";

    // The output cache activates a typed policy per request from the container, so the length
    // arrives as bound options rather than as a value.
    public NegativeCachePolicy(Microsoft.Extensions.Options.IOptions<NegativeCacheOptions> options) =>
        Ttl = TimeSpan.FromSeconds(Math.Max(0, options.Value.NegativeSeconds));

    public TimeSpan Ttl { get; }

    public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken ct)
    {
        if (Ttl <= TimeSpan.Zero) return ValueTask.CompletedTask;

        var request = context.HttpContext.Request;

        // The same conditions the default policy applies: a read, by nobody in particular.
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
            return ValueTask.CompletedTask;
        if (!StringValues.IsNullOrEmpty(request.Headers.Authorization)
            || context.HttpContext.User.Identity?.IsAuthenticated == true)
            return ValueTask.CompletedTask;

        // Whether a route's own policy has already decided to store. Remembered on the request,
        // because the middleware activates a typed policy afresh for each hook: the instance that
        // answers at response time is not the one that ran here.
        context.HttpContext.Items[ComposedKey] = context.AllowCacheStorage;

        context.EnableOutputCaching = true;
        context.AllowCacheLookup = true;

        // Storage has to be allowed now or the middleware neither buffers the response nor asks
        // again at response time; the answer is narrowed to the miss once the status is known.
        context.AllowCacheStorage = true;

        // Composed after a route's own policy where one exists, so what that policy decided about
        // the key is left alone; alone, every query key is part of the miss.
        if (StringValues.IsNullOrEmpty(context.CacheVaryByRules.QueryKeys))
            context.CacheVaryByRules.QueryKeys = "*";

        if (!context.Tags.Contains(PublishedContentCacheEviction.PublicContentTag))
            context.Tags.Add(PublishedContentCacheEviction.PublicContentTag);

        return ValueTask.CompletedTask;
    }

    public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken ct) =>
        ValueTask.CompletedTask;

    public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken ct)
    {
        if (Ttl <= TimeSpan.Zero) return ValueTask.CompletedTask;

        var response = context.HttpContext.Response;
        var composed = context.HttpContext.Items[ComposedKey] is true;

        if (response.StatusCode == StatusCodes.Status404NotFound
            && StringValues.IsNullOrEmpty(response.Headers.SetCookie))
        {
            context.AllowCacheStorage = true;
            context.ResponseExpirationTimeSpan = Ttl;
        }
        else if (!composed)
        {
            // Alone on the route, this policy stores the miss and nothing else. Composed with the
            // route's own, whatever that policy decided about its 200 stands.
            context.AllowCacheStorage = false;
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>Bound from the OutputCache section. Zero switches negative caching off.</summary>
public sealed class NegativeCacheOptions
{
    public int NegativeSeconds { get; set; } = 60;
}
