using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class PortfolioRepository : IPortfolioRepository
{
    private readonly FolioDbContext _db;

    public PortfolioRepository(FolioDbContext db) => _db = db;

    public Task<Portfolio?> GetById(PortfolioId id, CancellationToken ct) =>
        _db.Portfolios.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<Portfolio?> GetBySlug(string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult<Portfolio?>(null);
        return _db.Portfolios.FirstOrDefaultAsync(p => p.Slug == parsed.Value, ct);
    }

    public async Task<IReadOnlyList<Portfolio>> ListByOwner(UserId ownerId, CancellationToken ct) =>
        await _db.Portfolios.AsNoTracking().Where(p => p.OwnerId == ownerId).ToListAsync(ct);

    public Task<bool> SlugExists(string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult(false);
        return _db.Portfolios.AnyAsync(p => p.Slug == parsed.Value, ct);
    }

    public void Add(Portfolio portfolio) => _db.Portfolios.Add(portfolio);
    public void Remove(Portfolio portfolio) => _db.Portfolios.Remove(portfolio);
}
