using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Reads <c>UpdatedAtUtc</c> off the shadow properties, in two queries rather than per row.
///
/// <para>Projected in SQL: the whole point is a date per item, and materialising the aggregates to
/// get it would load every JSON column on the page to read one column that is not in them.</para>
/// </summary>
public sealed class ContentTimestamps : IContentTimestamps
{
    private readonly FolioDbContext _db;

    public ContentTimestamps(FolioDbContext db) => _db = db;

    public async Task<LastModified> ForPortfolio(PortfolioId portfolioId, CancellationToken ct)
    {
        var portfolio = await _db.Portfolios
            .Where(p => p.Id == portfolioId)
            .Select(p => EF.Property<DateTimeOffset>(p, TimestampInterceptor.UpdatedAt))
            .FirstOrDefaultAsync(ct);

        var items = await _db.WorkItems
            .Where(w => w.PortfolioId == portfolioId)
            .Select(w => new { w.Id, At = EF.Property<DateTimeOffset>(w, TimestampInterceptor.UpdatedAt) })
            .ToDictionaryAsync(x => x.Id, x => x.At, ct);

        return new LastModified(portfolio, items);
    }
}
