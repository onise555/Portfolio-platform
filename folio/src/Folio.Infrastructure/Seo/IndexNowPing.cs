using System.Net.Http.Json;
using Folio.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Seo;

public sealed class IndexNowOptions
{
    /// <summary>The shared key. Nothing is announced without one.</summary>
    public string? Key { get; set; }

    /// <summary>Where the key file is served from, if it is not at the root under the key's name.</summary>
    public string? KeyLocation { get; set; }

    public string Endpoint { get; set; } = "https://api.indexnow.org/indexnow";
}

/// <summary>
/// IndexNow, the one protocol Bing, Yandex, Seznam and Naver all accept and Google ignores.
///
/// <para>BUILD-PLAN U6. Off unless a key is configured, and silent when it is off: announcing to
/// an endpoint that will reject an unkeyed request would be a network round trip on every publish
/// in exchange for a 4xx.</para>
///
/// <para>Every failure is swallowed and logged at Information rather than Warning. The publish has
/// already happened and is already correct; a search engine being slow, unreachable or unhappy
/// with the request is not a fault in this system and should not read like one in its logs.</para>
/// </summary>
public sealed class IndexNowPing : ISearchEnginePing
{
    private readonly HttpClient _http;
    private readonly IOptions<IndexNowOptions> _options;
    private readonly ILogger<IndexNowPing> _logger;

    public IndexNowPing(HttpClient http, IOptions<IndexNowOptions> options, ILogger<IndexNowPing> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public async Task Announce(string url, CancellationToken ct)
    {
        var key = _options.Value.Key;

        if (string.IsNullOrWhiteSpace(key)) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed)) return;

        try
        {
            var response = await _http.PostAsJsonAsync(_options.Value.Endpoint, new
            {
                host = parsed.Host,
                key,
                keyLocation = _options.Value.KeyLocation,
                urlList = new[] { url },
            }, ct);

            _logger.LogInformation(
                "Announced {Url} to IndexNow ({Status}).", url, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogInformation(ex, "IndexNow did not accept {Url}; the publish stands.", url);
        }
    }
}
