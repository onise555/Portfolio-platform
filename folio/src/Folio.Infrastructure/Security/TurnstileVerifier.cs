using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Folio.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Security;

public sealed class TurnstileOptions
{
    /// <summary>The site's secret. Nothing is verified without one, and nothing is refused either.</summary>
    public string? SecretKey { get; set; }

    /// <summary>
    /// The public key the page renders the widget with. Without it a configured secret refuses
    /// every form, because no page can mint the token it checks - the preflight says so.
    /// </summary>
    public string? SiteKey { get; set; }

    public string Endpoint { get; set; } = "https://challenges.cloudflare.com/turnstile/v0/siteverify";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(SecretKey);
}

/// <summary>
/// Cloudflare Turnstile's siteverify, behind the resilient client every outbound call uses.
///
/// <para>Off without a secret (ADR-25), and open when Cloudflare itself does not answer: a form
/// that cannot be sent because a third party is down is the outage SPEC 9 says this site does
/// not have, and the honeypot and the timing check still stand. A token that is missing or that
/// Cloudflare rejects is refused - that is the check working, not the service failing.</para>
/// </summary>
public sealed class TurnstileVerifier : ITurnstileVerifier
{
    private readonly HttpClient _http;
    private readonly IOptions<TurnstileOptions> _options;
    private readonly ILogger<TurnstileVerifier> _logger;

    public TurnstileVerifier(HttpClient http, IOptions<TurnstileOptions> options, ILogger<TurnstileVerifier> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public bool IsEnabled => _options.Value.IsConfigured;

    public string? SiteKey => IsEnabled && !string.IsNullOrWhiteSpace(_options.Value.SiteKey) ? _options.Value.SiteKey : null;

    public async Task<bool> Verify(string? token, CancellationToken ct)
    {
        if (!IsEnabled) return true;
        if (string.IsNullOrWhiteSpace(token)) return false;

        var form = new Dictionary<string, string>
        {
            ["secret"] = _options.Value.SecretKey!,
            ["response"] = token,
        };

        try
        {
            using var content = new FormUrlEncodedContent(form);
            using var response = await _http.PostAsync(_options.Value.Endpoint, content, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Turnstile answered {Status}; the submission stands on the honeypot and timing checks.",
                    (int)response.StatusCode);
                return true;
            }

            var verdict = await response.Content.ReadFromJsonAsync<SiteVerify>(cancellationToken: ct);

            if (verdict is { Success: false })
                _logger.LogInformation("Turnstile refused a token ({Codes}).",
                    string.Join(", ", verdict.ErrorCodes ?? Array.Empty<string>()));

            return verdict?.Success == true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex,
                "Turnstile could not be reached; the submission stands on the honeypot and timing checks.");
            return true;
        }
    }

    private sealed record SiteVerify(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("error-codes")] string[]? ErrorCodes);
}
