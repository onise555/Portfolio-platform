using System.Net.Http.Json;
using System.Text.Json;

namespace Folio.Infrastructure.Assistant;

/// <summary>
/// One Messages API call, made the same way by every feature that asks the model: the assistant,
/// the CV reader, the alt-text suggester, the feedback screen and the reply drafter.
///
/// <para>The current models think before they answer, always, and the thinking is counted in
/// <c>max_tokens</c>: a cap sized for the answer alone (200 tokens for an alt text) could be spent
/// before a word of it was written, and the feature fell back without saying why. So the depth is
/// set (<see cref="ModelOptions.Effort"/>, low for these short, grounded answers), each caller asks
/// for room above its answer, and an answer is read only when the model finished it - a refusal or a
/// cut-off is the caller's fallback, not half a reply. When a safety classifier declines, the API
/// re-runs the request on a model it picks (<see cref="ModelOptions.Fallback"/>), inside the call.</para>
/// </summary>
internal static class ModelCall
{
    public const string FallbackBeta = "server-side-fallback-2026-07-01";

    public static HttpRequestMessage Request(ModelOptions options, int maxTokens, string? system, object messages)
    {
        var body = new Dictionary<string, object?>
        {
            ["model"] = options.Model,
            ["max_tokens"] = maxTokens,
            ["messages"] = messages,
        };
        if (system is not null) body["system"] = system;
        if (!string.IsNullOrWhiteSpace(options.Effort)) body["output_config"] = new { effort = options.Effort };
        if (options.Fallback) body["fallbacks"] = "default";

        var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint) { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("x-api-key", options.ApiKey);
        request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
        if (options.Fallback) request.Headers.TryAddWithoutValidation("anthropic-beta", FallbackBeta);
        return request;
    }

    /// <summary>The answer's text (thinking and fallback blocks are not it), what it cost, and why it stopped.</summary>
    public static async Task<ModelAnswer> Read(HttpResponseMessage response, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = document.RootElement;
        var text = root.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array
            ? string.Concat(content.EnumerateArray()
                .Where(block => block.TryGetProperty("type", out var type) && type.GetString() == "text")
                .Select(block => block.TryGetProperty("text", out var t) ? t.GetString() : null))
            : null;
        var stop = root.TryGetProperty("stop_reason", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
        long tokens = 0;
        if (root.TryGetProperty("usage", out var usage))
        {
            if (usage.TryGetProperty("input_tokens", out var i) && i.TryGetInt64(out var inTokens)) tokens += inTokens;
            if (usage.TryGetProperty("output_tokens", out var o) && o.TryGetInt64(out var outTokens)) tokens += outTokens;
        }
        return new ModelAnswer(string.IsNullOrWhiteSpace(text) ? null : text, tokens, stop);
    }
}

/// <summary>What one call returned. <see cref="Finished"/> is false for a refusal and for an answer cut off at the cap.</summary>
internal sealed record ModelAnswer(string? Text, long Tokens, string? StopReason)
{
    public bool Finished => Text is not null && StopReason is "end_turn" or "stop_sequence";
}
