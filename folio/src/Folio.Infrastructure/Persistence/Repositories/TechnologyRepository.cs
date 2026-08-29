using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class TechnologyRepository : ITechnologyRepository
{
    /// <summary>A hard ceiling on reference reads: bounded by nature, but not by the database.</summary>
    private const int ReferenceDataCap = 500;

    private readonly FolioDbContext _db;

    public TechnologyRepository(FolioDbContext db) => _db = db;

    public Task<Technology?> GetById(TechnologyId id, CancellationToken ct) =>
        _db.Technologies.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<Technology>> GetByIds(
        IReadOnlyList<TechnologyId> ids, CancellationToken ct) =>
        await _db.Technologies.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync(ct);

    public async Task<IReadOnlyList<Technology>> List(CancellationToken ct) =>
        await _db.Technologies.AsNoTracking().OrderBy(t => t.Name).Take(ReferenceDataCap).ToListAsync(ct);

    public Task<bool> NameExists(string name, CancellationToken ct) =>
        _db.Technologies.AnyAsync(t => t.Name == name, ct);

    public void Add(Technology technology) => _db.Technologies.Add(technology);
    public void Remove(Technology technology) => _db.Technologies.Remove(technology);
}
