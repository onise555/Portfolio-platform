using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Folio.Application.Abstractions;
using Folio.Application.Assistant.Tools;
using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Assistant;

public sealed class ModelOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string Endpoint { get; set; } = "https://api.anthropic.com/v1/messages";
    public string Model { get; set; } = "claude-sonnet-4-5";
    public int MaxTokens { get; set; } = 800;

    /// <summary>Tokens per day before the assistant answers from retrieval alone. Zero means no cap.</summary>
    public long DailyTokenBudget { get; set; } = 200_000;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>
/// Retrieval first, then the model, and the model only says what the retrieval put in front
/// of it (SPEC §3.1, §3.2). The whole exchange is structured: the model answers with JSON -
/// an answer, the paths it cites, and at most one tool it proposes - and each part is checked
/// before it is believed. A citation that names nothing retrieved is dropped; an answer with
/// no surviving citation falls back to the retrieval's own sentence; a tool the face may not
/// use is dropped. The model proposes, the aggregate decides (SPEC §15.7).
///
/// <para>Topic guard, budget and cache are the three gates in front of the call. Nothing
/// retrieved means nothing to ground an answer in, so the model is not asked. The daily token
/// budget and the identical-question cache are SPEC §3.4's cost controls. Every failure of
/// the call itself - a refusal, a timeout, unparseable JSON - is the retrieval answer, never a
/// 500 (SPEC §9: AI down → the FAQ-style answer).</para>
/// </summary>
public sealed class ModelResponder : IAssistantResponder
{
    private readonly GroundedResponder _retrieval;
    private readonly ISearchIndex _search;
    private readonly HttpClient _http;
    private readonly IOptions<ModelOptions> _options;
    private readonly AnswerCache _cache;
    private readonly ModelBudget _budget;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<ModelResponder> _logger;

    public ModelResponder(
        GroundedResponder retrieval, ISearchIndex search, HttpClient http,
        IOptions<ModelOptions> options, AnswerCache cache, ModelBudget budget,
        IDateTimeProvider clock, ILogger<ModelResponder> logger)
    {
        _retrieval = retrieval;
        _search = search;
        _http = http;
        _options = options;
        _cache = cache;
        _budget = budget;
        _clock = clock;
        _logger = logger;
    }

    public async Task<Result<AssistantReply>> Respond(
        Conversation conversation, string message, CancellationToken ct)
    {
        var grounded = await _retrieval.Respond(conversation, message, ct);
        if (grounded.IsFailure) return grounded;

        var options = _options.Value;
        if (!options.IsConfigured) return grounded;

        // A tool request was recognised, or nothing was found: either way there is nothing for
        // the model to improve on, and the second case is the topic guard.
        if (grounded.Value.Proposal is not null || grounded.Value.Citations is not { Count: > 0 })
            return grounded;

        var now = _clock.UtcNow;
        if (_cache.TryGet(conversation.PortfolioId, message, now, out var cached)) return Result<AssistantReply>.Ok(cached);
        if (!_budget.Allows(now, options.DailyTokenBudget))
        {
            _logger.LogWarning("The model's daily budget is spent; answering from retrieval.");
            return grounded;
        }

        var hits = await _search.Search(conversation.PortfolioId, message,
            Folio.Application.Common.PageRequest.Of(1, 5), ct);
        var material = hits.Items.Count > 0 ? hits.Items : [];
        var allowedPaths = material.Select(h => h.Path).ToHashSet(StringComparer.Ordinal);
        var tools = AssistantTools.For(conversation.Face);

        var system = new StringBuilder()
            .AppendLine("You are the assistant on a portfolio site. Answer only from MATERIAL. If MATERIAL does not contain the answer, say so plainly.")
            .AppendLine("Reply with one JSON object and nothing else: {\"answer\": string, \"citations\": [path], \"tool\": {\"name\": string, \"arguments\": object} | null}.")
            .AppendLine("citations may only contain paths that appear in MATERIAL. Propose a tool only when the visitor asked for exactly that; otherwise tool is null.")
            .AppendLine("TOOLS:")
            .AppendJoin("\n", tools.Select(t => $"- {t.Name}: {t.Description} Arguments: " +
                string.Join(", ", t.Parameters.Select(p => $"{p.Name} ({p.Type}{(p.Required ? ", required" : "")})"))))
            .AppendLine()
            .AppendLine("MATERIAL:")
            .AppendJoin("\n", material.Select(h => $"- path: {h.Path} | title: {h.Title} | {h.Snippet}"))
            .ToString();

        var transcript = conversation.Turns
            .TakeLast(10)
            .Where(t => t.Role is not TurnRole.System)
            .Select(t => new { role = t.Role == TurnRole.Assistant ? "assistant" : "user", content = t.Text })
            .ToList();

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint)
            {
                Content = JsonContent.Create(new
                {
                    model = options.Model,
                    max_tokens = options.MaxTokens,
                    system,
                    messages = transcript,
                }),
            };
            request.Headers.TryAddWithoutValidation("x-api-key", options.ApiKey);
            request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");

            var response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("The model answered {Status}; falling back to the retrieval answer.", (int)response.StatusCode);
                return grounded;
            }

            var (text, tokens) = await Read(response, ct);
            _budget.Record(now, tokens);

            var reply = Parse(text, allowedPaths, tools);
            if (reply is null) return grounded;

            _cache.Put(conversation.PortfolioId, message, reply, now);
            return Result<AssistantReply>.Ok(reply);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "The model could not be reached; used the retrieval answer.");
            return grounded;
        }
    }

    /// <summary>
    /// The model's JSON, checked part by part. Null means "use the retrieval answer": no
    /// parseable object, an empty answer, or an answer whose every citation was invented.
    /// </summary>
    internal static AssistantReply? Parse(string? text, IReadOnlySet<string> allowedPaths, IReadOnlyList<ToolDefinition> tools)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start) return null;

        try
        {
            using var document = JsonDocument.Parse(text[start..(end + 1)]);
            var root = document.RootElement;
            var answer = root.TryGetProperty("answer", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
            if (string.IsNullOrWhiteSpace(answer)) return null;

            var citations = root.TryGetProperty("citations", out var c) && c.ValueKind == JsonValueKind.Array
                ? c.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString()!).Where(allowedPaths.Contains).Distinct().ToList()
                : [];
            if (citations.Count == 0) return null;

            AssistantProposal? proposal = null;
            if (root.TryGetProperty("tool", out var t) && t.ValueKind == JsonValueKind.Object
                && t.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
            {
                var name = AssistantToolNames.Normalise(n.GetString());
                if (tools.Any(d => d.Name == name))
                    proposal = new AssistantProposal(name,
                        t.TryGetProperty("arguments", out var args) && args.ValueKind == JsonValueKind.Object ? args.GetRawText() : "{}");
            }

            return new AssistantReply(answer.Trim(), proposal, citations);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<(string? Text, long Tokens)> Read(HttpResponseMessage response, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var text = document.RootElement.TryGetProperty("content", out var content)
            ? string.Concat(content.EnumerateArray()
                .Where(block => block.TryGetProperty("type", out var type) && type.GetString() == "text")
                .Select(block => block.TryGetProperty("text", out var t) ? t.GetString() : null))
            : null;
        long tokens = 0;
        if (document.RootElement.TryGetProperty("usage", out var usage))
        {
            if (usage.TryGetProperty("input_tokens", out var i) && i.TryGetInt64(out var inTokens)) tokens += inTokens;
            if (usage.TryGetProperty("output_tokens", out var o) && o.TryGetInt64(out var outTokens)) tokens += outTokens;
        }
        return (text, tokens);
    }
}
