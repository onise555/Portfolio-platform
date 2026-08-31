using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Thread = Folio.Domain.Threads.Thread;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class ThreadRepository : IThreadRepository
{
    private readonly FolioDbContext _db;

    public ThreadRepository(FolioDbContext db) => _db = db;

    public Task<Thread?> GetById(ThreadId id, CancellationToken ct) =>
        _db.Threads.FirstOrDefaultAsync(t => t.Id == id, ct);

    /// <summary>
    /// Ordered, untracked, and unpaged. A portfolio has a handful of throughlines by nature: the
    /// whole idea is a short list of claims, and one that needed paging would have stopped being
    /// an argument and become a tag cloud.
    /// </summary>
    public async Task<IReadOnlyList<Thread>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        await _db.Threads.AsNoTracking()
            .Where(t => t.PortfolioId == portfolioId)
            .OrderBy(t => t.Order)
            .ToListAsync(ct);

    public void Add(Thread thread) => _db.Threads.Add(thread);
    public void Remove(Thread thread) => _db.Threads.Remove(thread);
}
