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

        var portfolio = await _db.Portfolios.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == portfolioId, ct);
        if (portfolio is null) return Page<SearchHitDto>.Empty(page);

        var slug = portfolio.Slug.Value;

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
            .Select(w => new { w.Id, w.Title, w.Summary, w.Slug })
            .ToListAsync(ct);

        var hits = rows
            // One kind, because there is one entity here now. It stays on the contract because
            // search will grow to cover portfolios and pages, and a result that cannot say what
            // it is cannot be rendered with the right icon.
            .Select(r => new SearchHitDto("work", r.Id.Value, r.Title,
                Snippet(r.Summary), $"/p/{slug}/{r.Slug.Value}"))
            .ToList();

        return new Page<SearchHitDto>(hits, total, page.Number, page.Size);
    }

    private static string Snippet(string text) =>
        text.Length <= 160 ? text : text[..157] + "...";
}
