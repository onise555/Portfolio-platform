using System.Collections.Concurrent;
using Folio.Domain.Common;

namespace Folio.Infrastructure.Search;

/// <summary>
/// One chunk of a published piece, with its vector. The path is what a search hit links to and
/// the title is what it shows; both are kept here so a semantic hit needs no second query.
/// </summary>
public sealed record CorpusChunk(
    Guid WorkItemId, string Title, string Snippet, string Path, string Text, float[] Vector);

/// <summary>
/// SPEC §18's answer to "do I need a vector database": no. A portfolio is a few hundred chunks,
/// so the whole corpus sits in memory and a query is one cosine pass over it. Rebuilt when a
/// piece is published or taken down, built lazily the first time a portfolio is searched.
///
/// <para>One instance per process. A second instance builds its own copy from the same rows,
/// which costs one embedding call per portfolio per restart and nothing else.</para>
/// </summary>
public sealed class EmbeddingCorpus
{
    private readonly ConcurrentDictionary<Guid, IReadOnlyList<CorpusChunk>> _chunks = new();

    public bool Has(PortfolioId portfolioId) => _chunks.ContainsKey(portfolioId.Value);

    public int ChunkCount(PortfolioId portfolioId) =>
        _chunks.TryGetValue(portfolioId.Value, out var chunks) ? chunks.Count : 0;

    public void Replace(PortfolioId portfolioId, IReadOnlyList<CorpusChunk> chunks) =>
        _chunks[portfolioId.Value] = chunks;

    public void Forget(PortfolioId portfolioId) => _chunks.TryRemove(portfolioId.Value, out _);

    /// <summary>
    /// The pieces nearest the query, best first, one entry per piece (its best chunk), at or
    /// above the score given. Cosine over unit-length vectors is a dot product; the vectors are
    /// normalised once when they enter the corpus, and the query once per search.
    /// </summary>
    public IReadOnlyList<(CorpusChunk Chunk, float Score)> Nearest(
        PortfolioId portfolioId, float[] query, int take, float minimumScore)
    {
        if (!_chunks.TryGetValue(portfolioId.Value, out var chunks) || chunks.Count == 0)
            return Array.Empty<(CorpusChunk, float)>();

        var unit = Normalise(query);

        return chunks
            .Select(c => (Chunk: c, Score: Dot(c.Vector, unit)))
            .Where(s => s.Score >= minimumScore)
            .GroupBy(s => s.Chunk.WorkItemId)
            .Select(g => g.OrderByDescending(s => s.Score).First())
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.Chunk.WorkItemId)
            .Take(take)
            .ToList();
    }

    public static float[] Normalise(float[] vector)
    {
        double sum = 0;
        foreach (var v in vector) sum += (double)v * v;
        if (sum == 0) return vector;
        var inverse = (float)(1 / Math.Sqrt(sum));
        var unit = new float[vector.Length];
        for (var i = 0; i < vector.Length; i++) unit[i] = vector[i] * inverse;
        return unit;
    }

    private static float Dot(float[] a, float[] b)
    {
        if (a.Length != b.Length) return 0;
        double sum = 0;
        for (var i = 0; i < a.Length; i++) sum += (double)a[i] * b[i];
        return (float)sum;
    }
}
