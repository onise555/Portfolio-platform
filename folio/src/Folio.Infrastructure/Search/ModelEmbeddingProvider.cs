using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Infrastructure.Assistant;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Search;

/// <summary>
/// An embeddings endpoint in the shape every vendor has converged on: <c>{model, input[]}</c> in,
/// <c>{data[{embedding[]}], usage{total_tokens}}</c> out. Batched, budgeted, and never the reason
/// a search fails: any trouble here is an empty answer and the caller's exact match.
/// </summary>
public sealed class ModelEmbeddingProvider : IEmbeddingProvider
{
    private const int BatchSize = 64;

    private readonly HttpClient _http;
    private readonly IOptions<EmbeddingOptions> _options;
    private readonly EmbeddingBudget _budget;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<ModelEmbeddingProvider> _logger;

    public ModelEmbeddingProvider(
        HttpClient http, IOptions<EmbeddingOptions> options, EmbeddingBudget budget,
        IDateTimeProvider clock, ILogger<ModelEmbeddingProvider> logger)
    {
        _http = http;
        _options = options;
        _budget = budget;
        _clock = clock;
        _logger = logger;
    }

    public bool IsAvailable => _options.Value.IsConfigured;

    public async Task<IReadOnlyList<float[]>> Embed(IReadOnlyList<string> texts, CancellationToken ct)
    {
        var options = _options.Value;
        if (!options.IsConfigured || texts.Count == 0) return Array.Empty<float[]>();

        var now = _clock.UtcNow;
        if (!_budget.Allows(now, options.DailyTokenBudget))
        {
            _logger.LogInformation("Embedding budget for the day is spent; search answers from SQL alone.");
            return Array.Empty<float[]>();
        }

        var vectors = new List<float[]>(texts.Count);

        try
        {
            for (var offset = 0; offset < texts.Count; offset += BatchSize)
            {
                var batch = texts.Skip(offset).Take(BatchSize).ToList();

                using var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint)
                {
                    Content = JsonContent.Create(new { model = options.Model, input = batch }),
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

                using var response = await _http.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Embedding endpoint answered {Status}; search answers from SQL alone.",
                        (int)response.StatusCode);
                    return Array.Empty<float[]>();
                }

                var body = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(cancellationToken: ct);
                if (body?.Data is null || body.Data.Count != batch.Count)
                {
                    _logger.LogWarning("Embedding endpoint answered with {Count} vectors for {Asked} texts.",
                        body?.Data?.Count ?? 0, batch.Count);
                    return Array.Empty<float[]>();
                }

                // The usage the endpoint reports when it reports it; four characters a token when
                // it does not, which is the estimate every tokenizer agrees on to within a third.
                _budget.Record(now, body.Usage?.TotalTokens ?? batch.Sum(t => t.Length / 4 + 1));

                vectors.AddRange(body.Data.OrderBy(d => d.Index).Select(d => d.Embedding));
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or Polly.ExecutionRejectedException or JsonException)
        {
            _logger.LogWarning(e, "Embedding call failed; search answers from SQL alone.");
            return Array.Empty<float[]>();
        }

        return vectors;
    }

    private sealed record EmbeddingResponse(
        [property: JsonPropertyName("data")] List<EmbeddingRow>? Data,
        [property: JsonPropertyName("usage")] EmbeddingUsage? Usage);

    private sealed record EmbeddingRow(
        [property: JsonPropertyName("index")] int Index,
        [property: JsonPropertyName("embedding")] float[] Embedding);

    private sealed record EmbeddingUsage(
        [property: JsonPropertyName("total_tokens")] long TotalTokens);
}

/// <summary>
/// The embedding calls' own daily cap. The same shape as <see cref="ModelBudget"/> and kept
/// apart from it on purpose: a day of searches must not silence the assistant, nor the other
/// way round.
/// </summary>
public sealed class EmbeddingBudget
{
    private readonly ModelBudget _counter = new();

    public bool Allows(DateTimeOffset now, long limit) => _counter.Allows(now, limit);

    public void Record(DateTimeOffset now, long tokens) => _counter.Record(now, tokens);

    public long UsedToday(DateTimeOffset now) => _counter.UsedToday(now);
}
