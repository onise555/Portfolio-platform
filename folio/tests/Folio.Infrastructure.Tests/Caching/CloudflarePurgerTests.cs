using System.Net;
using System.Text;
using Folio.Infrastructure.Caching;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The Cloudflare purger against a handler that plays the API: off without a zone and a token,
/// one well-formed call with one, and a failure that stays a log line.
/// </summary>
public static class CloudflarePurgerTests
{
    public static async Task Run()
    {
        Check.Section("Edge / purge-by-tag is off without credentials and honest with them");

        var untouched = new Scripted(_ => throw new InvalidOperationException("not called"));
        var off = Purger(new CloudflareOptions(), untouched);

        Check.True(!off.IsEnabled, "with no zone and no token the purger reports itself off");
        await off.PurgeTags(new[] { "public-content" }, default);
        Check.True(untouched.Calls == 0, "and a purge asks Cloudflare nothing");

        var cloudflare = new Scripted(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"success\":true}", Encoding.UTF8, "application/json"),
        });

        var on = Purger(new CloudflareOptions { ZoneId = "zone-1", ApiToken = "token-1" }, cloudflare);
        Check.True(on.IsEnabled, "with both it is on");

        await on.PurgeTags(new[] { "public-content", "cv" }, default);

        Check.True(cloudflare.Calls == 1, "one purge is one call");
        Check.True(cloudflare.LastRequest?.Method == HttpMethod.Post
                   && cloudflare.LastRequest.RequestUri!.AbsolutePath.EndsWith("/zones/zone-1/purge_cache", StringComparison.Ordinal),
            $"a POST to the zone's purge_cache ({cloudflare.LastRequest?.RequestUri})");
        Check.True(cloudflare.LastRequest?.Headers.Authorization?.ToString() == "Bearer token-1",
            "bearing the token");
        Check.True(cloudflare.LastBody is not null
                   && cloudflare.LastBody.Contains("\"tags\":[\"public-content\",\"cv\"]", StringComparison.Ordinal),
            $"with the tags as Cloudflare wants them (got {cloudflare.LastBody})");

        await on.PurgeTags(Array.Empty<string>(), default);
        Check.True(cloudflare.Calls == 1, "and nothing is sent for no tags");

        var down = Purger(new CloudflareOptions { ZoneId = "zone-1", ApiToken = "token-1" },
            new Scripted(_ => throw new HttpRequestException("connection refused")));
        await down.PurgeTags(new[] { "public-content" }, default);
        Check.True(true, "a purge that cannot reach Cloudflare is a log line, not an exception");
    }

    private static CloudflarePurger Purger(CloudflareOptions options, HttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(options), NullLogger<CloudflarePurger>.Instance);

    private sealed class Scripted : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;

        public Scripted(Func<HttpRequestMessage, HttpResponseMessage> answer) => _answer = answer;

        public int Calls { get; private set; }
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            LastRequest = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return _answer(request);
        }
    }
}
