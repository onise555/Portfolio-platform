using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Visits;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Visits;

public sealed class VisitSessionRepository : IVisitSessionRepository
{
    private readonly FolioDbContext _db;

    public VisitSessionRepository(FolioDbContext db) => _db = db;

    /// <summary>Tracked: the batch that follows mutates it and the shadow concurrency stamp has to travel with it.</summary>
    public Task<VisitSession?> GetBySession(PortfolioId portfolioId, string sessionId, CancellationToken ct) =>
        _db.VisitSessions.FirstOrDefaultAsync(s => s.PortfolioId == portfolioId && s.SessionId == sessionId, ct);

    public async Task<IReadOnlyList<VisitSession>> ListRecent(
        PortfolioId portfolioId, int take, CancellationToken ct, DateTimeOffset? before = null) =>
        await _db.VisitSessions.AsNoTracking()
            .Where(s => s.PortfolioId == portfolioId && (before == null || s.LastSeenAt < before))
            .OrderByDescending(s => s.LastSeenAt)
            .Take(take)
            .ToListAsync(ct);

    public void Add(VisitSession session) => _db.VisitSessions.Add(session);
}

public sealed class VisitRollupRepository : IVisitRollupRepository
{
    private readonly FolioDbContext _db;

    public VisitRollupRepository(FolioDbContext db) => _db = db;

    public async Task<IReadOnlyList<VisitDailyRollup>> ListBetween(
        PortfolioId portfolioId, DateOnly from, DateOnly to, CancellationToken ct) =>
        await _db.VisitDailyRollups.AsNoTracking()
            .Where(r => r.PortfolioId == portfolioId && r.Date >= from && r.Date <= to)
            .OrderBy(r => r.Date)
            .ToListAsync(ct);
}
