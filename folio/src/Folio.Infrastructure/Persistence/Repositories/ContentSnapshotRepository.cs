using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Content;
using Folio.Domain.Presentation;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class ContentSnapshotRepository : IContentSnapshotRepository
{
    private readonly FolioDbContext _db;

    public ContentSnapshotRepository(FolioDbContext db) => _db = db;

    public Task<ContentSnapshot?> GetById(SnapshotId id, CancellationToken ct) =>
        _db.ContentSnapshots.FirstOrDefaultAsync(s => s.Id == id, ct);

    /// <summary>
    /// Newest first, and tracked rather than no-tracking: every caller either relabels one or
    /// prunes the tail, and a read that had to be re-fetched to be written would be two queries
    /// pretending to be one.
    /// </summary>
    public async Task<IReadOnlyList<ContentSnapshot>> ForWorkItem(WorkItemId workItemId, CancellationToken ct) =>
        await _db.ContentSnapshots
            .Where(s => s.WorkItem == workItemId)
            .OrderByDescending(s => s.Revision)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ContentSnapshot>> ForPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        await _db.ContentSnapshots
            .Where(s => s.Portfolio == portfolioId)
            .OrderByDescending(s => s.Revision)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ContentSnapshot>> ForProfile(PresentationProfileId profileId, CancellationToken ct) =>
        await _db.ContentSnapshots
            .Where(s => s.Profile == profileId)
            .OrderByDescending(s => s.Revision)
            .ToListAsync(ct);

    public void Add(ContentSnapshot snapshot) => _db.ContentSnapshots.Add(snapshot);
    public void Remove(ContentSnapshot snapshot) => _db.ContentSnapshots.Remove(snapshot);
}
