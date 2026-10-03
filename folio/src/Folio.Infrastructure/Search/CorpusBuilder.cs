using System.Text;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Projections;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Search;

/// <summary>
/// Reads a portfolio's published pieces, cuts them into chunks a vector can stand for, embeds
/// them in one call and hands the result to the corpus. Called on publish, on withdrawal, and
/// lazily by the first search that finds no corpus for a portfolio.
///
/// <para>Chunks are the title with the summary, then each block's flattened text in pieces of
/// at most <see cref="ChunkLength"/> characters cut at sentence ends. The block rows are the
/// same projection the SQL scan reads, so the two searches see the same words.</para>
/// </summary>
public sealed class CorpusBuilder
{
    public const int ChunkLength = 600;
    public const int MaxChunksPerItem = 12;

    private readonly FolioDbContext _db;
    private readonly IEmbeddingProvider _embeddings;
    private readonly EmbeddingCorpus _corpus;

    public CorpusBuilder(FolioDbContext db, IEmbeddingProvider embeddings, EmbeddingCorpus corpus)
    {
        _db = db;
        _embeddings = embeddings;
        _corpus = corpus;
    }

    /// <summary>
    /// True when the corpus now holds this portfolio. False when the provider could not embed,
    /// in which case nothing is stored: a half-built corpus would answer some questions and not
    /// others, and the next search tries again.
    /// </summary>
    public async Task<bool> Rebuild(PortfolioId portfolioId, CancellationToken ct)
    {
        if (!_embeddings.IsAvailable) return false;

        var portfolioSlug = await _db.Portfolios.AsNoTracking()
            .Where(p => p.Id == portfolioId)
            .Select(p => p.Slug.Value)
            .FirstOrDefaultAsync(ct);

        if (portfolioSlug is null)
        {
            _corpus.Forget(portfolioId);
            return true;
        }

        var items = await _db.WorkItems.AsNoTracking()
            .Where(w => w.PortfolioId == portfolioId && w.State == PublicationState.Published)
            .Select(w => new { w.Id, w.Title, w.Summary, Slug = w.Slug.Value })
            .ToListAsync(ct);

        if (items.Count == 0)
        {
            _corpus.Replace(portfolioId, Array.Empty<CorpusChunk>());
            return true;
        }

        var ids = items.Select(i => i.Id).ToList();
        var blocks = await _db.Set<WorkItemBlockRow>().AsNoTracking()
            .Where(b => ids.Contains(b.WorkItemId))
            .OrderBy(b => b.WorkItemId).ThenBy(b => b.Order)
            .Select(b => new { b.WorkItemId, b.Text })
            .ToListAsync(ct);

        var texts = new List<(Guid Id, string Title, string Snippet, string Path, string Text)>();
        foreach (var item in items)
        {
            var path = $"/p/{portfolioSlug}/{item.Slug}";
            var snippet = item.Summary.Length <= 160 ? item.Summary : item.Summary[..157] + "...";
            texts.Add((item.Id.Value, item.Title, snippet, path, $"{item.Title}. {item.Summary}"));

            var body = string.Join("\n", blocks.Where(b => b.WorkItemId == item.Id).Select(b => b.Text));
            foreach (var chunk in Chunks(body).Take(MaxChunksPerItem - 1))
                texts.Add((item.Id.Value, item.Title, snippet, path, chunk));
        }

        var vectors = await _embeddings.Embed(texts.Select(t => t.Text).ToList(), ct);
        if (vectors.Count != texts.Count) return false;

        _corpus.Replace(portfolioId, texts
            .Select((t, i) => new CorpusChunk(t.Id, t.Title, t.Snippet, t.Path, t.Text,
                EmbeddingCorpus.Normalise(vectors[i])))
            .ToList());
        return true;
    }

    /// <summary>Pieces of at most <see cref="ChunkLength"/> characters, cut where a sentence ends.</summary>
    public static IEnumerable<string> Chunks(string text)
    {
        var current = new StringBuilder();
        foreach (var sentence in Sentences(text))
        {
            if (current.Length > 0 && current.Length + sentence.Length + 1 > ChunkLength)
            {
                yield return current.ToString();
                current.Clear();
            }

            if (sentence.Length > ChunkLength)
            {
                if (current.Length > 0)
                {
                    yield return current.ToString();
                    current.Clear();
                }
                for (var i = 0; i < sentence.Length; i += ChunkLength)
                    yield return sentence.Substring(i, Math.Min(ChunkLength, sentence.Length - i));
                continue;
            }

            if (current.Length > 0) current.Append(' ');
            current.Append(sentence);
        }

        if (current.Length > 0) yield return current.ToString();
    }

    private static IEnumerable<string> Sentences(string text)
    {
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is '.' or '!' or '?' or '\n' && (i + 1 == text.Length || char.IsWhiteSpace(text[i + 1])))
            {
                var sentence = text[start..(i + 1)].Trim();
                if (sentence.Length > 0) yield return sentence;
                start = i + 1;
            }
        }

        if (start < text.Length && text[start..].Trim() is { Length: > 0 } tail) yield return tail;
    }
}
