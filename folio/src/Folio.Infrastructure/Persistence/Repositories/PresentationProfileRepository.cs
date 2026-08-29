using Folio.Application.Abstractions;
using Folio.Application.Common;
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
    public void Remove(PresentationProfile profile) => _db.PresentationProfiles.Remove(profile);
}
