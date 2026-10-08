using Folio.Application.Abstractions;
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
        await _db.Technologies.AsNoTracking().OrderBy(t => t.Order).ThenBy(t => t.Name).Take(ReferenceDataCap).ToListAsync(ct);

    public Task<bool> SlugExists(string slug, CancellationToken ct)

    {

        // Parsed rather than compared as text: something that is not a slug is not

        // in the table, and answering that without a round trip is the same answer.

        var parsed = Slug.Create(slug);

        if (parsed.IsFailure) return Task.FromResult(false);

        return _db.Technologies.AnyAsync(x => x.Slug == parsed.Value, ct);

    }


    public Task<bool> NameExists(string name, CancellationToken ct) =>
        _db.Technologies.AnyAsync(t => t.Name == name, ct);

    public void Add(Technology technology) => _db.Technologies.Add(technology);
    public void Remove(Technology technology) => _db.Technologies.Remove(technology);
}
