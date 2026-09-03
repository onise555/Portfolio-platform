using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Presentation;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class PresentationProfileRepository : IPresentationProfileRepository
{
    private readonly FolioDbContext _db;

    public PresentationProfileRepository(FolioDbContext db) => _db = db;

    public Task<PresentationProfile?> GetById(PresentationProfileId id, CancellationToken ct) =>
        _db.PresentationProfiles.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<PresentationProfile>> ListByPortfolio(
        PortfolioId portfolioId, CancellationToken ct) =>
        await _db.PresentationProfiles.AsNoTracking()
            .Where(p => p.PortfolioId == portfolioId)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);

    public void Add(PresentationProfile profile) => _db.PresentationProfiles.Add(profile);
    /// <summary>Tracked, so the shadow concurrency stamp travels with the row it deletes.</summary>
    public async Task<IReadOnlyList<PresentationProfile>> ListAllForDeletion(
        PortfolioId portfolioId, CancellationToken ct) =>
        await _db.PresentationProfiles.Where(x => x.PortfolioId == portfolioId).ToListAsync(ct);

    public void Remove(PresentationProfile profile) => _db.PresentationProfiles.Remove(profile);
}
