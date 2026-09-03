using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Sharing;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class ShareLinkRepository : IShareLinkRepository
{
    /// <summary>A hard ceiling on reference reads: bounded by nature, but not by the database.</summary>
    private const int ReferenceDataCap = 500;

    private readonly FolioDbContext _db;

    public ShareLinkRepository(FolioDbContext db) => _db = db;

    public Task<ShareLink?> GetById(ShareLinkId id, CancellationToken ct) =>
        _db.ShareLinks.FirstOrDefaultAsync(l => l.Id == id, ct);

    public Task<ShareLink?> GetByToken(string token, CancellationToken ct)
    {
        // Hash what was presented and compare hashes in SQL. The stored value cannot be turned
        // back into a token, so this is the only way a link is ever found - which is the point.
        var parsed = ShareToken.FromPlaintext(token);
        if (parsed.IsFailure) return Task.FromResult<ShareLink?>(null);
        return _db.ShareLinks.FirstOrDefaultAsync(l => l.Token == parsed.Value, ct);
    }

    public async Task<IReadOnlyList<ShareLink>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
        await _db.ShareLinks.AsNoTracking()
            .Where(l => l.PortfolioId == portfolioId)
            .OrderByDescending(l => l.CreatedAt)
            .Take(ReferenceDataCap)
            .ToListAsync(ct);

    public Task<int> CountCreatedSince(PortfolioId portfolioId, DateTimeOffset since, CancellationToken ct) =>
        _db.ShareLinks.CountAsync(l => l.PortfolioId == portfolioId && l.CreatedAt >= since, ct);

    public void Add(ShareLink link) => _db.ShareLinks.Add(link);
    /// <summary>Tracked, so the shadow concurrency stamp travels with the row it deletes.</summary>
    public async Task<IReadOnlyList<ShareLink>> ListAllForDeletion(
        PortfolioId portfolioId, CancellationToken ct) =>
        await _db.ShareLinks.Where(x => x.PortfolioId == portfolioId).ToListAsync(ct);

    public void Remove(ShareLink link) => _db.ShareLinks.Remove(link);
}
