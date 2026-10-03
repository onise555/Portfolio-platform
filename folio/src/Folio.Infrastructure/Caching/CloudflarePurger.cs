using System.Net.Http.Headers;
using System.Net.Http.Json;
using Folio.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Caching;

public sealed class CloudflareOptions
{
    public string? ZoneId { get; set; }

    /// <summary>A token scoped to Zone › Cache Purge on the one zone. Nothing wider is needed.</summary>
    public string? ApiToken { get; set; }

    public string Endpoint { get; set; } = "https://api.cloudflare.com/client/v4";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ZoneId) && !string.IsNullOrWhiteSpace(ApiToken);
}

/// <summary>
/// Cloudflare's purge-by-tag, the call SPEC 6.1 ends its eviction chain with.
///
/// <para>Off without a zone and a token (ADR-25). Every failure is logged and swallowed: the
/// publish is committed and the origin's caches are already clear, and an edge that goes on
/// serving the old page for its remaining minutes is a slow CDN, not a failed publish.</para>
/// </summary>
public sealed class CloudflarePurger : ICdnPurger
{
    private readonly HttpClient _http;
    private readonly IOptions<CloudflareOptions> _options;
    private readonly ILogger<CloudflarePurger> _logger;

    public CloudflarePurger(HttpClient http, IOptions<CloudflareOptions> options, ILogger<CloudflarePurger> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public bool IsEnabled => _options.Value.IsConfigured;

    public async Task PurgeTags(IReadOnlyCollection<string> tags, CancellationToken ct)
    {
        if (!IsEnabled || tags.Count == 0) return;

        var options = _options.Value;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"{options.Endpoint.TrimEnd('/')}/zones/{options.ZoneId}/purge_cache")
            {
                Content = JsonContent.Create(new { tags }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiToken);

            using var response = await _http.SendAsync(request, ct);

            if (response.IsSuccessStatusCode)
                _logger.LogInformation("Purged {Count} tag(s) at the edge.", tags.Count);
            else
                _logger.LogWarning("Cloudflare answered {Status} to a purge; the edge will age out on its own.",
                    (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Cloudflare could not be reached for a purge; the edge will age out on its own.");
        }
    }
}
