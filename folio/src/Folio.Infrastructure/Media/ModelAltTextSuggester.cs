using System.Net.Http.Json;
using System.Text.Json;
using Folio.Application.Abstractions;
using Folio.Infrastructure.Assistant;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Media;

/// <summary>
/// Asks the same model the assistant uses to describe an image.
///
/// <para>Shares <see cref="ModelOptions"/> rather than introducing a second key and endpoint:
/// there is one model configured for this deployment or there is none, and two half-configured
/// integrations is a worse state than one.</para>
///
/// <para>Every failure answers null. A model that is unreachable, slow, or returns something
/// unexpected must not stop an upload — the owner has always been able to write their own
/// sentence, and that is what happens when this has nothing to say.</para>
/// </summary>
public sealed class ModelAltTextSuggester : IAltTextSuggester
{
    /// <summary>
    /// What the model is asked for. Specific, because the failure mode of a vague prompt is a
    /// caption rather than alt text: "a beautiful lighthouse at sunset" describes the photograph
    /// to somebody who can see it, and tells a screen reader nothing it needs.
    /// </summary>
    private const string Instruction =
        "Write alt text for this image, for a screen reader on a professional portfolio. "
        + "One sentence, under 120 characters. Describe what is in the image and what it shows, "
        + "not how it looks or how good it is. Do not begin with \"image of\" or \"photo of\". "
        + "Reply with the sentence and nothing else.";

    /// <summary>What the API will accept. Anything else is not sent rather than sent and refused.</summary>
    private static readonly string[] Supported = ["image/jpeg", "image/png", "image/gif", "image/webp"];

    /// <summary>
    /// Five megabytes, which is the API's own ceiling for an inline image. A larger upload is
    /// legitimate here - the media cap is 20 MB - so this declines rather than fails: the owner
    /// writes the sentence for their poster-sized still, as they always have.
    /// </summary>
    private const int MaxBytes = 5 * 1024 * 1024;

    private readonly HttpClient _http;
    private readonly IOptions<ModelOptions> _options;
    private readonly ILogger<ModelAltTextSuggester> _logger;

    public ModelAltTextSuggester(
        HttpClient http, IOptions<ModelOptions> options, ILogger<ModelAltTextSuggester> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public async Task<string?> Suggest(byte[] image, string contentType, CancellationToken ct)
    {
        var options = _options.Value;

        if (!options.IsConfigured) return null;
        if (image.Length == 0 || image.Length > MaxBytes) return null;
        if (!Supported.Contains(contentType, StringComparer.OrdinalIgnoreCase)) return null;

        try
        {
            var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint)
            {
                Content = JsonContent.Create(new
                {
                    model = options.Model,
                    max_tokens = 200,
                    messages = new[]
                    {
                        new
                        {
                            role = "user",
                            content = new object[]
                            {
                                new
                                {
                                    type = "image",
                                    source = new
                                    {
                                        type = "base64",
                                        media_type = contentType.ToLowerInvariant(),
                                        data = Convert.ToBase64String(image),
                                    },
                                },
                                new { type = "text", text = Instruction },
                            },
                        },
                    },
                }),
            };

            request.Headers.TryAddWithoutValidation("x-api-key", options.ApiKey);
            request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");

            var response = await _http.SendAsync(request, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogInformation(
                    "No alt text suggestion: the model answered {Status}.", (int)response.StatusCode);
                return null;
            }

            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));

            var text = body.RootElement
                .GetProperty("content")
                .EnumerateArray()
                .Where(part => part.GetProperty("type").GetString() == "text")
                .Select(part => part.GetProperty("text").GetString())
                .FirstOrDefault();

            var suggestion = text?.Trim().Trim('"');

            // A model that answered with a paragraph has not answered the question, and pasting it
            // into a field the domain caps would only move the refusal.
            return string.IsNullOrWhiteSpace(suggestion) || suggestion.Length > 300 ? null : suggestion;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogInformation(ex, "No alt text suggestion: the call did not complete.");
            return null;
        }
    }
}
