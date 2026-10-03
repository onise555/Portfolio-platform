namespace Folio.Infrastructure.Search;

/// <summary>
/// The <c>Embeddings</c> section. Absent means no semantic search (ADR-25); present means an
/// OpenAI-shaped embeddings endpoint - Voyage, OpenAI, a local server speaking the same JSON.
/// </summary>
public sealed class EmbeddingOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string Endpoint { get; set; } = "https://api.voyageai.com/v1/embeddings";
    public string Model { get; set; } = "voyage-3-lite";

    /// <summary>Tokens per day across every embedding call. Zero means no cap. Shares nothing with the model's own budget: a chat and a search are different costs.</summary>
    public long DailyTokenBudget { get; set; } = 500_000;

    /// <summary>Cosine below which a semantic hit is noise rather than an answer.</summary>
    public float MinimumScore { get; set; } = 0.3f;

    /// <summary>How many semantic hits can follow the exact ones.</summary>
    public int MaxHits { get; set; } = 10;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}
