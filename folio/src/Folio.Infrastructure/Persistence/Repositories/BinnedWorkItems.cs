using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

/// <summary>
/// The two reads that are allowed to see past the bin's query filter.
///
/// <para>Tracked, unlike most reads here, because both callers write: one restores the item and
/// one destroys it. And <c>IgnoreQueryFilters</c> appears in exactly this file, so the answer to
/// "what can see a deleted work item" is a list of two methods rather than a search of the
/// codebase.</para>
/// </summary>
public sealed class BinnedWorkItems : IBinnedWorkItems
{
    private readonly FolioDbContext _db;

    public BinnedWorkItems(FolioDbContext db) => _db = db;

    public Task<WorkItem?> GetById(WorkItemId id, CancellationToken ct) =>
        _db.WorkItems.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == id, ct);

    public Task<WorkItem?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult<WorkItem?>(null);

        return _db.WorkItems.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(w => w.PortfolioId == portfolioId && w.Slug == parsed.Value && w.DeletedAt != null, ct);
    }

    public async Task<IReadOnlyList<WorkItem>> ListForPortfolio(
        PortfolioId portfolioId, CancellationToken ct) =>
        await _db.WorkItems.IgnoreQueryFilters()
            .Where(w => w.PortfolioId == portfolioId && w.DeletedAt != null)
            .OrderByDescending(w => w.DeletedAt)
            .ToListAsync(ct);
}
