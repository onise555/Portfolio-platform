using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Search;

/// <summary>
/// Exact matches first, then meaning (SPEC §3.1, §18). The SQL scan answers as it always did;
/// when an embedding provider exists, the pieces nearest the question that the scan did not
/// already find follow it. The same index feeds the assistant's retrieval, so the chat and
/// <c>/search</c> share one corpus, which is what SPEC §18 asks.
///
/// <para>Paging: the exact hits occupy the first positions of the combined list and the semantic
/// hits the positions after them, so a page past the exact results is filled from the corpus
/// rather than left short. A piece the scan matched on an earlier page is kept out of the
/// semantic tail only when this page saw it; the corpus is small enough that the rare repeat
/// across pages is a cheaper flaw than a second count query.</para>
///
/// <para>Three things in front of the provider: it may be absent, the day's budget may be spent,
/// and an identical question is embedded once. None of them is a failure of search.</para>
/// </summary>
public sealed class SemanticSearchIndex : ISearchIndex
{
    private readonly SqlSearchIndex _exact;
    private readonly IEmbeddingProvider _embeddings;
    private readonly EmbeddingCorpus _corpus;
    private readonly CorpusBuilder _builder;
    private readonly QueryEmbeddingCache _cache;
    private readonly IOptions<EmbeddingOptions> _options;

    public SemanticSearchIndex(
        SqlSearchIndex exact, IEmbeddingProvider embeddings, EmbeddingCorpus corpus,
        CorpusBuilder builder, QueryEmbeddingCache cache, IOptions<EmbeddingOptions> options)
    {
        _exact = exact;
        _embeddings = embeddings;
        _corpus = corpus;
        _builder = builder;
        _cache = cache;
        _options = options;
    }

    public async Task<Page<SearchHitDto>> Search(
        PortfolioId portfolioId, string term, PageRequest page, CancellationToken ct)
    {
        var exact = await _exact.Search(portfolioId, term, page, ct);

        if (!_embeddings.IsAvailable) return exact;

        // A page the exact matches fill on their own needs nothing from the corpus.
        if (exact.TotalCount >= page.Skip + page.Size) return exact;

        if (!_corpus.Has(portfolioId) && !await _builder.Rebuild(portfolioId, ct)) return exact;

        var vector = await QueryVector(term, ct);
        if (vector is null) return exact;

        var options = _options.Value;
        var seen = exact.Items.Select(h => h.Id).ToHashSet();
        var semantic = _corpus
            .Nearest(portfolioId, vector, options.MaxHits + seen.Count, options.MinimumScore)
            .Where(s => !seen.Contains(s.Chunk.WorkItemId))
            .Take(options.MaxHits)
            .Select(s => new SearchHitDto("work", s.Chunk.WorkItemId, s.Chunk.Title, s.Chunk.Snippet, s.Chunk.Path))
            .ToList();

        if (semantic.Count == 0) return exact;

        // Positions [0, exact.TotalCount) belong to the scan; the semantic tail starts after.
        var tailStart = Math.Max(0, page.Skip - exact.TotalCount);
        var room = page.Size - exact.Items.Count;
        var tail = semantic.Skip(tailStart).Take(room).ToList();

        return new Page<SearchHitDto>(
            exact.Items.Concat(tail).ToList(),
            exact.TotalCount + semantic.Count,
            page.Number, page.Size);
    }

    private async Task<float[]?> QueryVector(string term, CancellationToken ct)
    {
        if (_cache.TryGet(term, out var cached)) return cached;

        var vectors = await _embeddings.Embed(new[] { term }, ct);
        if (vectors.Count != 1) return null;

        var vector = EmbeddingCorpus.Normalise(vectors[0]);
        _cache.Put(term, vector);
        return vector;
    }
}

/// <summary>
/// SPEC §3.4's identical-question rule applied to the question's vector: the same words, in any
/// case and spacing, are embedded once. Bounded, and cleared whole rather than evicted, because
/// the entries are cheap and the policy is simpler to reason about.
/// </summary>
public sealed class QueryEmbeddingCache
{
    private const int MaxEntries = 4_000;
    private readonly ConcurrentDictionary<string, float[]> _entries = new();

    public bool TryGet(string term, out float[] vector) => _entries.TryGetValue(Key(term), out vector!);

    public void Put(string term, float[] vector)
    {
        if (_entries.Count >= MaxEntries) _entries.Clear();
        _entries[Key(term)] = vector;
    }

    private static string Key(string term)
    {
        var normalised = string.Join(' ', term.ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalised)));
    }
}
