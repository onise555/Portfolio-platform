using System.Net.Http.Json;
using System.Text.Json;
using Folio.Application.Abstractions;
using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Assistant;

public sealed class ModelOptions
{
    /// <summary>Empty until somebody sets it. Without a key this responder is never registered.</summary>
    public string ApiKey { get; set; } = string.Empty;

    public string Endpoint { get; set; } = "https://api.anthropic.com/v1/messages";
    public string Model { get; set; } = "claude-sonnet-4-5";
    public int MaxTokens { get; set; } = 800;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>
/// The generation half of SPEC 3's grounded RAG: a language model, given the passages the
/// retrieval half found and told to answer only from them.
///
/// <para>Grounding is the whole design. The model is handed the search results and instructed
/// that they are the only material it may use - and when the search returns nothing, the model is
/// never called at all. A model asked about a portfolio it cannot see will describe a plausible
/// one, and a plausible fabrication about somebody's work is the single worst thing this feature
/// could produce.</para>
///
/// <para>It composes with <see cref="GroundedResponder"/> rather than replacing it: retrieval
/// still decides what the answer may be about, and the model only decides how it reads. If the
/// call fails, the retrieval answer is returned instead - a plainer answer beats an error.</para>
///
/// <para>Proposals stay out of the model's hands. SPEC 16.1's confirm step is a property of
/// <see cref="Conversation"/>, and a responder that could mint one by emitting the right JSON
/// would put the safety of an outward-facing action back inside the prompt.</para>
/// </summary>
public sealed class ModelResponder : IAssistantResponder
{
    private readonly GroundedResponder _retrieval;
    private readonly HttpClient _http;
    private readonly IOptions<ModelOptions> _options;
    private readonly ILogger<ModelResponder> _logger;

    public ModelResponder(
        GroundedResponder retrieval, HttpClient http,
        IOptions<ModelOptions> options, ILogger<ModelResponder> logger)
    {
        _retrieval = retrieval;
        _http = http;
        _options = options;
        _logger = logger;
    }

    public async Task<Result<AssistantReply>> Respond(
        Conversation conversation, string message, CancellationToken ct)
    {
        var grounded = await _retrieval.Respond(conversation, message, ct);
        if (grounded.IsFailure) return grounded;

        var options = _options.Value;
        if (!options.IsConfigured) return grounded;

        // Nothing was found, so there is nothing to ground an answer in. Saying so is the correct
        // answer and the model is not asked to improve on it.
        if (grounded.Value.Text.StartsWith("Nothing in this portfolio", StringComparison.Ordinal))
            return grounded;

        var transcript = conversation.Turns
            .TakeLast(10)
            .Select(t => new { role = t.Role == TurnRole.Assistant ? "assistant" : "user", content = t.Text })
            .ToList();

        transcript.Add(new
        {
            role = "user",
            content =
                "Answer the question using only the material below. If it does not contain the "
                + "answer, say so plainly rather than filling the gap.\n\n"
                + $"MATERIAL:\n{grounded.Value.Text}\n\nQUESTION:\n{message}",
        });

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint)
            {
                Content = JsonContent.Create(new
                {
                    model = options.Model,
                    max_tokens = options.MaxTokens,
                    messages = transcript,
                }),
            };

            request.Headers.TryAddWithoutValidation("x-api-key", options.ApiKey);
            request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");

            var response = await _http.SendAsync(request, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "The model answered {Status}; falling back to the retrieval answer.",
                    (int)response.StatusCode);

                return grounded;
            }

            var text = await ReadText(response, ct);

            // An empty completion is not an answer. Falling back is better than returning silence.
            return string.IsNullOrWhiteSpace(text)
                ? grounded
                : Result<AssistantReply>.Ok(new AssistantReply(text));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Never fails the turn. The visitor gets the retrieval answer, which is plainer and
            // still true, rather than an error.
            _logger.LogWarning(ex, "The model could not be reached; used the retrieval answer.");
            return grounded;
        }
    }

    private static async Task<string?> ReadText(HttpResponseMessage response, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));

        if (!document.RootElement.TryGetProperty("content", out var content)) return null;

        return string.Concat(content.EnumerateArray()
            .Where(block => block.TryGetProperty("type", out var type) && type.GetString() == "text")
            .Select(block => block.TryGetProperty("text", out var text) ? text.GetString() : null));
    }
}
