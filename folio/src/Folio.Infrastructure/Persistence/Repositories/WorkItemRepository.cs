using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Work;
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
        PortfolioId portfolioId, WorkKindFilter filter, bool publishedOnly, PageRequest page, CancellationToken ct)
    {
        var query = Filtered(portfolioId, filter, publishedOnly);

        var total = await query.CountAsync(ct);
        if (total == 0) return Page<WorkItemListRow>.Empty(page);

        // Projecting in SQL keeps the BlocksJson column out of the result set entirely.
        // Strongly-typed ids are selected as they are — unwrapping them inside the expression
        // tree would ask the provider to translate a value converter it cannot see through.
        var rows = await query
            .OrderByDescending(w => w.PublishedAt)
            .ThenBy(w => w.Title)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(w => new
            {
                w.Id,
                w.Kind,
                w.Title,
                w.Summary,
                w.Slug,
                w.CoverImage,
                w.State,
                w.PublishedAt,
                w.Period
            })
            .ToListAsync(ct);

        var mapped = rows
            .Select(r => new WorkItemListRow(
                r.Id.Value, r.Kind, r.Title, r.Summary, r.Slug.Value,
                r.CoverImage?.Value, r.State, r.PublishedAt, r.Period.Start, r.Period.End))
            .ToList();

        return new Page<WorkItemListRow>(mapped, total, page.Number, page.Size);
    }

    public async Task<IReadOnlyList<WorkItem>> ListAll(
        PortfolioId portfolioId, bool publishedOnly, CancellationToken ct) =>
        await Filtered(portfolioId, WorkKindFilter.All, publishedOnly)
            .OrderByDescending(w => w.PublishedAt)
            .ToListAsync(ct);

    private IQueryable<WorkItem> Filtered(PortfolioId portfolioId, WorkKindFilter filter, bool publishedOnly)
    {
        var query = _db.WorkItems.AsNoTracking().Where(w => w.PortfolioId == portfolioId);

        if (publishedOnly) query = query.Where(w => w.State == PublicationState.Published);

        return filter switch
        {
            WorkKindFilter.Software => query.Where(w => w.Kind == WorkKind.Software),
            WorkKindFilter.Media => query.Where(w => w.Kind == WorkKind.Media),
            WorkKindFilter.Design => query.Where(w => w.Kind == WorkKind.Design),
            _ => query
        };
    }

    public void Add(WorkItem item) => _db.WorkItems.Add(item);
    public void Remove(WorkItem item) => _db.WorkItems.Remove(item);
}
