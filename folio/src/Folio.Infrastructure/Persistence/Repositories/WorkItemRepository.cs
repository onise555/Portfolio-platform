using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Persistence.Projections;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class WorkItemRepository : IWorkItemRepository
{
    private readonly FolioDbContext _db;

    public WorkItemRepository(FolioDbContext db) => _db = db;

    // Tracked: a command is about to mutate this aggregate.
    public Task<WorkItem?> GetById(WorkItemId id, CancellationToken ct) =>
        _db.WorkItems.FirstOrDefaultAsync(w => w.Id == id, ct);

    // Untracked: only ever read and projected.
    public Task<WorkItem?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult<WorkItem?>(null);
        return _db.WorkItems.AsNoTracking()
            .FirstOrDefaultAsync(w => w.PortfolioId == portfolioId && w.Slug == parsed.Value, ct);
    }

    public Task<bool> SlugExists(PortfolioId portfolioId, string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult(false);
        return _db.WorkItems.AnyAsync(w => w.PortfolioId == portfolioId && w.Slug == parsed.Value, ct);
    }

    public async Task<Page<WorkItemListRow>> ListByPortfolio(
        PortfolioId portfolioId, WorkFilter filter, bool publishedOnly, PageRequest page, CancellationToken ct)
    {
        var query = Filtered(portfolioId, filter, publishedOnly);

        var total = await query.CountAsync(ct);
        if (total == 0) return Page<WorkItemListRow>.Empty(page);

        // Projecting in SQL keeps the BlocksJson and FacetsJson columns out of the result set
        // entirely. Strongly-typed ids are selected as they are - unwrapping them inside the
        // expression tree would ask the provider to translate a value converter it cannot see
        // through.
        var rows = await query
            .OrderByDescending(w => w.PublishedAt)
            .ThenBy(w => w.Title)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(w => new
            {
                w.Id,
                w.Title,
                w.Summary,
                w.Slug,
                w.CoverImage,
                w.State,
                w.PublishedAt,
                w.Period
            })
            .ToListAsync(ct);

        // A card shows which facets and disciplines an item has, and both live in projection
        // tables rather than in the row. Two set-based queries for the whole page, not one per
        // card: the alternative reads the JSON back for every row, which is the cost this list
        // was built to avoid.
        var ids = rows.Select(r => r.Id).ToList();

        var facets = (await _db.Set<WorkItemFacetRow>().AsNoTracking()
                .Where(r => ids.Contains(r.WorkItemId))
                .ToListAsync(ct))
            .GroupBy(r => r.WorkItemId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<FacetKind>)g.Select(r => r.Kind).ToList());

        var disciplines = (await _db.Set<WorkItemDisciplineRow>().AsNoTracking()
                .Where(r => ids.Contains(r.WorkItemId))
                .ToListAsync(ct))
            .GroupBy(r => r.WorkItemId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Guid>)g.Select(r => r.DisciplineId.Value).ToList());

        var mapped = rows
            .Select(r => new WorkItemListRow(
                r.Id.Value,
                facets.TryGetValue(r.Id, out var f) ? f : Array.Empty<FacetKind>(),
                disciplines.TryGetValue(r.Id, out var d) ? d : Array.Empty<Guid>(),
                r.Title, r.Summary, r.Slug.Value,
                r.CoverImage?.Value, r.State, r.PublishedAt, r.Period.Start, r.Period.End))
            .ToList();

        return new Page<WorkItemListRow>(mapped, total, page.Number, page.Size);
    }

    public async Task<IReadOnlyList<WorkItem>> ListAll(
        PortfolioId portfolioId, bool publishedOnly, CancellationToken ct) =>
        await Filtered(portfolioId, WorkFilter.All, publishedOnly)
            .OrderByDescending(w => w.PublishedAt)
            .ToListAsync(ct);

    /// <summary>
    /// Every dimension narrows in SQL, through the projection tables. This is the whole reason
    /// those tables exist: facets live in a JSON column, so "the work that has a game facet" is
    /// not a predicate any provider can index, and answering it in memory would mean reading
    /// every row of every portfolio to render one page of cards.
    /// </summary>
    private IQueryable<WorkItem> Filtered(PortfolioId portfolioId, WorkFilter filter, bool publishedOnly)
    {
        var query = _db.WorkItems.AsNoTracking().Where(w => w.PortfolioId == portfolioId);

        if (publishedOnly) query = query.Where(w => w.State == PublicationState.Published);

        if (filter.Facets.Count > 0)
        {
            var kinds = filter.Facets.ToList();
            query = query.Where(w => _db.Set<WorkItemFacetRow>()
                .Any(r => r.WorkItemId == w.Id && kinds.Contains(r.Kind)));
        }

        if (filter.Disciplines.Count > 0)
        {
            var ids = filter.Disciplines.ToList();
            query = query.Where(w => _db.Set<WorkItemDisciplineRow>()
                .Any(r => r.WorkItemId == w.Id && ids.Contains(r.DisciplineId)));
        }

        if (filter.Tags.Count > 0)
        {
            var ids = filter.Tags.ToList();
            query = query.Where(w => _db.Set<WorkItemTagRow>()
                .Any(r => r.WorkItemId == w.Id && ids.Contains(r.TagId)));
        }

        return query;
    }

    public void Add(WorkItem item) => _db.WorkItems.Add(item);
    public void Remove(WorkItem item) => _db.WorkItems.Remove(item);
}
