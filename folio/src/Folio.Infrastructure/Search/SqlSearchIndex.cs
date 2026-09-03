using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Persistence;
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
        var pattern = $"%{term.Trim()}%";

        var query = _db.WorkItems.AsNoTracking()
            .Where(w => w.PortfolioId == portfolioId
                        && w.State == PublicationState.Published
                        && (EF.Functions.Like(w.Title, pattern) || EF.Functions.Like(w.Summary, pattern)));

        var total = await query.CountAsync(ct);
        if (total == 0) return Page<SearchHitDto>.Empty(page);

        var rows = await query
            // Title matches outrank summary matches: a name is a stronger signal than a mention.
            // Ordered by an explicit 1/0 rather than a bare predicate — SQL Server cannot
            // ORDER BY a boolean, and spelling out the CASE WHEN removes the guesswork.
            .OrderByDescending(w => EF.Functions.Like(w.Title, pattern) ? 1 : 0)
            .ThenByDescending(w => w.PublishedAt)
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

    private static string Snippet(string text) =>
        text.Length <= 160 ? text : text[..157] + "...";
}
