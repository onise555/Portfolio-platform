using System.Security.Cryptography;
using System.Text;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;

namespace Folio.Application.Search;

public sealed record SearchPortfolioQuery(string PortfolioSlug, string Term, int? Page, int? Size)
    : IQuery<Page<SearchHitDto>>;

public sealed class SearchPortfolioHandler : IQueryHandler<SearchPortfolioQuery, Page<SearchHitDto>>
{
    private const int MinimumTermLength = 2;

    /// <summary>
    /// Longer than any title this system will store, and short enough that the pattern cannot
    /// become the expensive part. There was no ceiling: the term went into a LIKE pattern applied
    /// to five columns per row, and the endpoint caches on the URL, so an arbitrarily long term
    /// was an arbitrarily long scan and an arbitrarily large cache key, from an anonymous caller.
    /// </summary>
    private const int MaximumTermLength = 100;

    private readonly IPortfolioRepository _portfolios;
    private readonly ISearchIndex _index;
    private readonly ITechnologyRepository? _technologies;

    public SearchPortfolioHandler(IPortfolioRepository portfolios, ISearchIndex index, ITechnologyRepository? technologies = null)
    {
        _portfolios = portfolios;
        _index = index;
        _technologies = technologies;
    }

    public async Task<Result<Page<SearchHitDto>>> Handle(SearchPortfolioQuery q, CancellationToken ct)
    {
        var page = PageRequest.Of(q.Page, q.Size);

        var term = q.Term?.Trim() ?? string.Empty;
        if (term.Length < MinimumTermLength)
            return Result<Page<SearchHitDto>>.Fail(new Error("search.term_too_short",
                $"Search term must be at least {MinimumTermLength} characters."));

        if (term.Length > MaximumTermLength)
            return Result<Page<SearchHitDto>>.Fail(new Error("search.term_too_long",
                $"Search term must be at most {MaximumTermLength} characters."));

        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<Page<SearchHitDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        var found = await _index.Search(portfolio.Id, term, page, ct);

        // The About page answers too, as the sheet's ⌘K shows it: "Backend Engineer · Lumen Studio"
        // under the work, for a word that is in a job and not in a piece. The work keeps positions
        // [0, its total); the About hits take the positions after it, so paging stays whole.
        var about = await AboutHits(portfolio, term, ct);
        if (about.Count == 0) return Result<Page<SearchHitDto>>.Ok(found);

        var tailStart = Math.Max(0, page.Skip - found.TotalCount);
        var room = Math.Max(0, page.Size - found.Items.Count);
        return Result<Page<SearchHitDto>>.Ok(new Page<SearchHitDto>(
            found.Items.Concat(about.Skip(tailStart).Take(room)).ToList(),
            found.TotalCount + about.Count, page.Number, page.Size));
    }

    /// <summary>
    /// The history on About - the jobs, the schools, the certificates, the awards - matched the way
    /// the work is: every word of the term somewhere in the entry. Read from the portfolio already
    /// in hand and matched in memory, because a portfolio holds a few dozen of these; the jobs'
    /// tools are named in one read, and only when a job names any.
    /// </summary>
    private async Task<List<SearchHitDto>> AboutHits(Portfolio p, string term, CancellationToken ct)
    {
        var words = term.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(MaxWords).ToList();
        if (words.Count == 0) return new();

        bool Matches(IEnumerable<string?> texts)
        {
            var all = string.Join('\n', texts.Where(t => !string.IsNullOrWhiteSpace(t)));
            return words.All(w => all.Contains(w, StringComparison.OrdinalIgnoreCase));
        }

        var tools = _technologies is not null && p.Experience.Any(e => e.Technologies.Count > 0)
            ? await TechnologyNames.For(_technologies, p.Experience.SelectMany(e => e.Technologies), ct)
            : new Dictionary<Guid, string>();

        var hits = new List<SearchHitDto>();
        for (var i = 0; i < p.Experience.Count; i++)
        {
            var e = p.Experience[i];
            var named = e.Technologies.Select(t => tools.TryGetValue(t.Value, out var n) ? n : null);
            var body = e.Highlights.Prepend(e.Summary).ToList();
            if (Matches(body.Concat(named).Append(e.Role).Append(e.Company).Append(e.Location)))
                hits.Add(Hit(p, "experience", i, $"{e.Role} · {e.Company}", Snippet(body, words) ?? e.Location ?? e.Company, "experience"));
        }
        for (var i = 0; i < p.Education.Count; i++)
        {
            var e = p.Education[i];
            if (Matches(new[] { e.Program, e.Institution, e.Description }))
                hits.Add(Hit(p, "education", i, $"{e.Program} · {e.Institution}", Snippet(new[] { e.Description }, words) ?? e.Institution, "education"));
        }
        for (var i = 0; i < p.Certificates.Count; i++)
        {
            var c = p.Certificates[i];
            if (Matches(new[] { c.Title, c.Issuer, c.CredentialId }))
                hits.Add(Hit(p, "certificate", i, c.Title, c.CredentialId is null ? c.Issuer : $"{c.Issuer} · {c.CredentialId}", "certificates"));
        }
        for (var i = 0; i < p.Awards.Count; i++)
        {
            var a = p.Awards[i];
            if (Matches(new[] { a.Title, a.Issuer, a.Note }))
                hits.Add(Hit(p, "award", i, a.Title, Snippet(new[] { a.Note }, words) ?? a.Issuer, "awards"));
        }
        return hits;
    }

    /// <summary>
    /// One About hit. The id is the entry's place, hashed with the portfolio's: an entry has no
    /// id of its own, and a reader's list needs one that holds still between two searches.
    /// </summary>
    private static SearchHitDto Hit(Portfolio p, string kind, int index, string title, string snippet, string anchor) =>
        new(kind, new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{p.Id.Value}/{kind}/{index}")).AsSpan(0, 16)),
            title, snippet, $"{PublicPaths.About}#{anchor}");

    /// <summary>The first line that says one of the words - the first word first - cut to about
    /// 160 around it: "…replaced a nightly batch with an outbox and a worker." A word that only
    /// names the company ("upwork") leaves the line to the next word that a line does say.</summary>
    private static string? Snippet(IReadOnlyList<string?> texts, IReadOnlyList<string> words)
    {
        string? line = null;
        var word = words[0];
        foreach (var w in words)
        {
            line = texts.FirstOrDefault(t => t is not null && t.Contains(w, StringComparison.OrdinalIgnoreCase));
            if (line is not null) { word = w; break; }
        }
        line ??= texts.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
        if (line is null) return null;
        if (line.Length <= 160) return line;
        var at = Math.Max(0, line.IndexOf(word, StringComparison.OrdinalIgnoreCase) - 60);
        var cut = line.Substring(at, Math.Min(150, line.Length - at));
        return (at > 0 ? "…" : "") + cut + (at + cut.Length < line.Length ? "…" : "");
    }

    /// <summary>As the work's search: each word another comparison, so the count is bounded.</summary>
    private const int MaxWords = 6;
}
