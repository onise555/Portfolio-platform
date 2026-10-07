using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Search;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// SPEC §18: meaning after the exact match, from a corpus in memory, rebuilt on publish, with
/// no provider meaning no change. The provider here is a bag of synonyms, so the test owns what
/// "near" means and nothing in it depends on a vendor.
/// </summary>
public static class SemanticSearchTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Search / meaning follows the exact match");

        // The fixtures SearchTests left: "Nine Minutes" is "a short about a night shift"; nothing
        // published says "movie". That word is the whole test.
        var options = Options.Create(new EmbeddingOptions { ApiKey = "test", MinimumScore = 0.2f });
        var corpus = new EmbeddingCorpus();
        var cache = new QueryEmbeddingCache();
        var provider = new SynonymEmbeddings();

        await using (var db = harness.NewContext())
        {
            var none = Index(db, new NoEmbeddingProvider(), corpus, cache, options);
            var plain = await none.Search(portfolioId, "movie", PageRequest.Default, default);
            Check.True(plain.TotalCount == 0 && !corpus.Has(portfolioId),
                "without a provider search is the SQL scan, and no corpus is built");
        }

        await using (var db = harness.NewContext())
        {
            var index = Index(db, provider, corpus, cache, options);

            var byMeaning = await index.Search(portfolioId, "movie", PageRequest.Default, default);
            Check.True(byMeaning.Items.Any(h => h.Title == "Nine Minutes"),
                $"with one, a word nothing contains finds the piece it means ({byMeaning.TotalCount} hits)");
            Check.True(byMeaning.Items.All(h => h.Title != "Unfinished"),
                "and the corpus holds only what is published");
            Check.True(byMeaning.Items.All(h => h.Path.StartsWith("/work/", StringComparison.Ordinal) && h.Kind == "work"),
                "a semantic hit links where an exact one does");
            Check.True(corpus.Has(portfolioId) && corpus.ChunkCount(portfolioId) >= 4,
                $"the first search built the corpus ({corpus.ChunkCount(portfolioId)} chunks)");

            var embedded = provider.Calls;
            await index.Search(portfolioId, "  Movie ", PageRequest.Default, default);
            Check.True(provider.Calls == embedded,
                "the same question, in any case and spacing, is embedded once");

            // "short" is in the summary, so SQL finds Nine Minutes; the corpus would find it too.
            var both = await index.Search(portfolioId, "short", PageRequest.Default, default);
            Check.True(both.Items.Count(h => h.Title == "Nine Minutes") == 1 && both.TotalCount == both.Items.Count,
                $"a piece the scan already found is not listed twice ({both.TotalCount} hits)");

            var exactFirst = await index.Search(portfolioId, "C#", PageRequest.Default, default);
            Check.True(exactFirst.Items.Count > 0 && exactFirst.Items[0].Title == "Ability Forge",
                "exact matches come before the semantic tail");
        }

        // The corpus follows publication through the outbox.
        var reel = Published(portfolioId, clock, "Night Reel", "night-reel",
            "A picture shot over three nights.", FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director).Value);

        await using (var db = harness.NewContext())
        {
            db.WorkItems.Add(reel);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var index = Index(db, provider, corpus, cache, options);
            var stale = await index.Search(portfolioId, "movie", PageRequest.Default, default);
            Check.True(stale.Items.All(h => h.Title != "Night Reel"),
                "a piece published after the corpus was built is not yet in it");

            var refresher = new PublishedCorpusRefresher(
                new CorpusBuilder(db, provider, corpus), NullLogger<PublishedCorpusRefresher>.Instance);
            await refresher.Handle(new OutboxMessage
            {
                Type = nameof(WorkItemPublished),
                Payload = JsonStore.Write(new WorkItemPublished(reel.Id, portfolioId, reel.Slug.Value, clock.UtcNow)),
                OccurredAt = clock.UtcNow,
            }, default);

            var fresh = await index.Search(portfolioId, "movie", PageRequest.Default, default);
            Check.True(fresh.Items.Any(h => h.Title == "Night Reel"),
                "and is after the publish event rebuilt the corpus");
        }

        await using (var db = harness.NewContext())
        {
            // The day's budget: spent means the scan alone, not an error.
            var spent = new SynonymEmbeddings { Available = false };
            var index = Index(db, spent, new EmbeddingCorpus(), new QueryEmbeddingCache(), options);
            var plain = await index.Search(portfolioId, "movie", PageRequest.Default, default);
            Check.True(plain.TotalCount == 0, "a provider that cannot answer leaves the exact match standing");

            // And a corpus that cannot be built is not half built.
            var fails = new SynonymEmbeddings { Answers = false };
            var empty = new EmbeddingCorpus();
            var broken = Index(db, fails, empty, new QueryEmbeddingCache(), options);
            await broken.Search(portfolioId, "movie", PageRequest.Default, default);
            Check.True(!empty.Has(portfolioId), "an embedding call that fails stores nothing, so the next search tries again");

            // Paging: the semantic tail fills the page the exact hits leave short.
            var paged = Index(db, provider, corpus, cache, options);
            var one = await paged.Search(portfolioId, "movie", PageRequest.Of(1, 1), default);
            var two = await paged.Search(portfolioId, "movie", PageRequest.Of(2, 1), default);
            Check.True(one.Items.Count == 1 && two.Items.Count == 1 && one.Items[0].Id != two.Items[0].Id && one.TotalCount >= 2,
                $"semantic hits page one at a time without repeating ({one.TotalCount} total)");
        }

        Check.Section("Search / chunks cut where sentences end");

        var longText = string.Join(" ", Enumerable.Range(0, 40).Select(i => $"Sentence number {i} says a little."));
        var chunks = CorpusBuilder.Chunks(longText).ToList();
        Check.True(chunks.Count > 1 && chunks.All(c => c.Length <= CorpusBuilder.ChunkLength),
            $"a long body becomes several chunks under the limit ({chunks.Count})");
        Check.True(chunks.All(c => c.EndsWith('.')), "each cut at a sentence end");
        Check.True(CorpusBuilder.Chunks(new string('x', 1500)).Count() == 3,
            "a sentence longer than a chunk is cut by length rather than dropped");
        Check.True(!CorpusBuilder.Chunks("   ").Any(), "and whitespace is no chunk at all");
    }

    private static SemanticSearchIndex Index(
        FolioDbContext db, IEmbeddingProvider provider, EmbeddingCorpus corpus,
        QueryEmbeddingCache cache, IOptions<EmbeddingOptions> options) =>
        new(new SqlSearchIndex(db), provider, corpus, new CorpusBuilder(db, provider, corpus), cache, options);

    private static WorkItem Published(
        PortfolioId portfolioId, FixedClock clock, string title, string slug, string summary, WorkFacet facet)
    {
        var item = WorkItem.Create(portfolioId, title, summary, Slug.Create(slug).Value,
            DateRange.Create(new DateOnly(2026, 1, 1), null).Value, new[] { DisciplineId.New() }).Value;
        item.SetCover(MediaId.New());
        item.ReplaceBlocks(new ContentBlock[]
        {
            RichTextBlock.Create(0, Markdown.Create("## A page with words on it.").Value).Value
        });
        item.SetFacet(facet);
        item.Publish(clock);
        return item;
    }

    /// <summary>
    /// A bag of words where synonyms share a dimension. "movie", "picture", "short" and "film"
    /// are one axis; "game" and "prototype" another; every other word is its own.
    /// </summary>
    private sealed class SynonymEmbeddings : IEmbeddingProvider
    {
        private const int Dimensions = 128;
        private static readonly Dictionary<string, string> Synonyms = new(StringComparer.OrdinalIgnoreCase)
        {
            ["movie"] = "film",
            ["picture"] = "film",
            ["short"] = "film",
            ["film"] = "film",
            ["game"] = "game",
            ["prototype"] = "game",
        };

        public bool Available { get; init; } = true;
        public bool Answers { get; init; } = true;
        public int Calls { get; private set; }

        public bool IsAvailable => Available;

        public Task<IReadOnlyList<float[]>> Embed(IReadOnlyList<string> texts, CancellationToken ct)
        {
            Calls++;
            if (!Answers) return Task.FromResult<IReadOnlyList<float[]>>(Array.Empty<float[]>());

            return Task.FromResult<IReadOnlyList<float[]>>(texts.Select(Vector).ToList());
        }

        private static float[] Vector(string text)
        {
            var vector = new float[Dimensions];
            foreach (var raw in text.Split(new[] { ' ', '.', ',', '\n', '#' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = Synonyms.TryGetValue(raw, out var canonical) ? canonical : raw.ToLowerInvariant();
                var slot = Math.Abs(string.GetHashCode(word, StringComparison.Ordinal)) % Dimensions;
                vector[slot] += 1;
            }
            return vector;
        }
    }
}
