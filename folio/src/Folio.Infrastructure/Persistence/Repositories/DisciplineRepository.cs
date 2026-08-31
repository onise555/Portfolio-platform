using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class DisciplineRepository : IDisciplineRepository
{
    /// <summary>A hard ceiling on reference reads: bounded by nature, but not by the database.</summary>
    private const int ReferenceDataCap = 500;

    private readonly FolioDbContext _db;

    public DisciplineRepository(FolioDbContext db) => _db = db;

    public Task<Discipline?> GetById(DisciplineId id, CancellationToken ct) =>
        _db.Disciplines.FirstOrDefaultAsync(d => d.Id == id, ct);

    public async Task<IReadOnlyList<Discipline>> GetByIds(
        IReadOnlyList<DisciplineId> ids, CancellationToken ct) =>
        await _db.Disciplines.AsNoTracking().Where(d => ids.Contains(d.Id)).ToListAsync(ct);

    /// <summary>Ordered by the taxonomy's own Order, which is the order it is meant to be read in.</summary>
    public async Task<IReadOnlyList<Discipline>> List(CancellationToken ct) =>
        await _db.Disciplines.AsNoTracking()
            .OrderBy(d => d.Order).ThenBy(d => d.Name)
            .Take(ReferenceDataCap)
            .ToListAsync(ct);

    public Task<bool> NameExists(string name, CancellationToken ct) =>
        _db.Disciplines.AnyAsync(d => d.Name == name, ct);

    public Task<bool> SlugExists(string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult(false);
        return _db.Disciplines.AnyAsync(d => d.Slug == parsed.Value, ct);
    }

    public void Add(Discipline discipline) => _db.Disciplines.Add(discipline);
    public void Remove(Discipline discipline) => _db.Disciplines.Remove(discipline);
}
