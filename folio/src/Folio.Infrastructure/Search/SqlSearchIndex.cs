using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Projections;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Search;

/// <summary>
/// Search across a portfolio's published work. Deliberately a SQL LIKE scan: the corpus is a
/// few hundred rows, so a search cluster would be infrastructure without a problem to solve.
/// It sits behind ISearchIndex so semantic search can replace it without touching a use case.
/// </summary>
public sealed class SqlSearchIndex : ISearchIndex
{
    private readonly FolioDbContext _db;

    public SqlSearchIndex(FolioDbContext db) => _db = db;

    public async Task<Page<SearchHitDto>> Search(
        PortfolioId portfolioId, string term, PageRequest page, CancellationToken ct)
    {
        // Every word has to match something, rather than the whole phrase having to appear
        // verbatim. Two words went in as one LIKE pattern, so "unity shader" found only an item
        // whose text contained those eleven characters in that order - which is essentially never.
        // The assistant made this obvious: it reduces a question to its content words and joins
        // them, so every question of more than one word searched for a phrase nobody had written.
        //
        // Bounded, because each word is another set of five comparisons and the term is a public
        // input. Beyond the limit the extra words are dropped rather than the request refused: a
        // long question should search badly, not fail.
        var words = term.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(MaxWords)
            .Select(w => $"%{Escape(w)}%")
            .ToList();

        if (words.Count == 0) return Page<SearchHitDto>.Empty(page);

        // The first word decides the ranking below, so it is the one the caller led with.
        var pattern = words[0];

        // Title and summary are prose the owner happened to write; the taxonomy is what the work
        // actually is. Searching only the prose meant "C#" found a project only if those two
        // characters sat in a sentence somewhere - a Unity game whose C# lives in its
        // CodeFacet.TechStack, which is where a Unity game's C# belongs, did not come back at
        // all. That is the one search a portfolio exists to answer.
        //
        // EXISTS rather than a join, on the same projection tables the filter and FindRelated
        // already read: a join would multiply a row by its technologies and need a Distinct, and
        // both the count and the page must stay inside ARCHITECTURE 06's budget of two queries.
        var query = _db.WorkItems.AsNoTracking()
            .Where(w => w.PortfolioId == portfolioId
                        && w.State == PublicationState.Published
                        && (EF.Functions.Like(w.Title, pattern, Escaper)
                            || EF.Functions.Like(w.Summary, pattern, Escaper)
                            || _db.Set<WorkItemTechnologyRow>().Any(r => r.WorkItemId == w.Id
                                && _db.Technologies.Any(t => t.Id == r.TechnologyId
                                    && EF.Functions.Like(t.Name, pattern, Escaper)))
                            || _db.Set<WorkItemToolRow>().Any(r => r.WorkItemId == w.Id
                                && _db.Tools.Any(t => t.Id == r.ToolId
                                    && EF.Functions.Like(t.Name, pattern, Escaper)))
                            || _db.Set<WorkItemTagRow>().Any(r => r.WorkItemId == w.Id
                                && _db.Tags.Any(t => t.Id == r.TagId
                                    && EF.Functions.Like(t.Name, pattern, Escaper)))
                            // And the writing itself, which is the part somebody spent a week on
                            // and the only part that was never searchable: the bodies live in
                            // BlocksJson, and a JSON column is one opaque string to a LIKE.
                            || _db.Set<WorkItemBlockRow>().Any(r => r.WorkItemId == w.Id
                                && EF.Functions.Like(r.Text, pattern, Escaper))));

        foreach (var word in words.Skip(1))
        {
            var extra = word;
            query = query.Where(w => EF.Functions.Like(w.Title, extra, Escaper)
                                     || EF.Functions.Like(w.Summary, extra, Escaper)
                                     || _db.Set<WorkItemTechnologyRow>().Any(r => r.WorkItemId == w.Id
                                         && _db.Technologies.Any(t => t.Id == r.TechnologyId
                                             && EF.Functions.Like(t.Name, extra, Escaper)))
                                     || _db.Set<WorkItemToolRow>().Any(r => r.WorkItemId == w.Id
                                         && _db.Tools.Any(t => t.Id == r.ToolId
                                             && EF.Functions.Like(t.Name, extra, Escaper)))
                                     || _db.Set<WorkItemTagRow>().Any(r => r.WorkItemId == w.Id
                                         && _db.Tags.Any(t => t.Id == r.TagId
                                             && EF.Functions.Like(t.Name, extra, Escaper)))
                                     || _db.Set<WorkItemBlockRow>().Any(r => r.WorkItemId == w.Id
                                         && EF.Functions.Like(r.Text, extra, Escaper)));
        }

        var total = await query.CountAsync(ct);
        if (total == 0) return Page<SearchHitDto>.Empty(page);

        var rows = await query
            // Title matches outrank the rest: the piece called "Renderer" is a better answer for
            // "renderer" than one that merely mentions it, or one that happens to be tagged with
            // it. Below that the order is recency, which is the only other honest signal here.
            // Ordered by an explicit 1/0 rather than a bare predicate — SQL Server cannot
            // ORDER BY a boolean, and spelling out the CASE WHEN removes the guesswork.
            .OrderByDescending(w => EF.Functions.Like(w.Title, pattern, Escaper) ? 1 : 0)
            .ThenByDescending(w => w.PublishedAt)
            // The tiebreaker, and it is not cosmetic. Both keys above can tie - a scheduled
            // publisher can put two items live in the same instant, and neither has to match in
            // the title - and Skip/Take over an order that is not total is free to return the
            // same row on two pages and no row for another. Id is unique by construction, so
            // adding it makes the order total and the paging repeatable.
            .ThenBy(w => w.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            // Joined rather than fetched first. The portfolio row was being loaded on its own
            // beforehand purely to read one string for the result URL, which put every search at
            // three queries against ARCHITECTURE 06's budget of two - and the caller that had the
            // slug all along could not hand it over, because the other caller (the assistant) has
            // only an id. Joining serves both without either paying a round trip.
            .Join(_db.Portfolios.AsNoTracking(), w => w.PortfolioId, p => p.Id,
                (w, p) => new { w.Id, w.Title, w.Summary, w.Slug, PortfolioSlug = p.Slug })
            .ToListAsync(ct);

        var hits = rows
            // One kind, because there is one entity here now. It stays on the contract because
            // search will grow to cover portfolios and pages, and a result that cannot say what
            // it is cannot be rendered with the right icon.
            .Select(r => new SearchHitDto("work", r.Id.Value, r.Title,
                Snippet(r.Summary), $"/p/{r.PortfolioSlug.Value}/{r.Slug.Value}"))
            .ToList();

        return new Page<SearchHitDto>(hits, total, page.Number, page.Size);
    }

    /// <summary>
    /// How many words of a term are searched. Each one is another five comparisons per row, and
    /// the term comes from a query string, so the count is bounded rather than trusted.
    /// </summary>
    private const int MaxWords = 6;

    private const string Escaper = "\\";

    /// <summary>
    /// Makes a search term mean itself.
    ///
    /// <para>The term was interpolated straight into <c>%...%</c> and handed to LIKE, so its own
    /// metacharacters were operators rather than text. <c>%%</c> is two characters, which clears
    /// the minimum-length guard, and expands to a pattern that matches every published item -
    /// search became "list everything". <c>_</c> matched any single character, so a term found
    /// work it does not name. And on SQL Server, but not on SQLite, <c>[</c> opens a character
    /// class: <c>[a-z]</c> typed into the box was a range, and an unclosed bracket quietly matched
    /// nothing at all - a difference between the test provider and the deployed one, which is the
    /// class of bug ADR-19 exists to keep out.</para>
    ///
    /// <para>Escaping rather than stripping, because the characters are legitimate in a title: a
    /// C# project called <c>100% coverage</c> should be findable by typing what it is called. The
    /// backslash goes first, or it would escape the escapes added after it.</para>
    /// </summary>
    private static string Escape(string term) => term
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal)
        .Replace("_", "\\_", StringComparison.Ordinal)
        .Replace("[", "\\[", StringComparison.Ordinal);

    private static string Snippet(string text) =>
        text.Length <= 160 ? text : text[..157] + "...";
}
