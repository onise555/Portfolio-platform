using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class TagRepository : ITagRepository
{
    /// <summary>A hard ceiling on reference reads: bounded by nature, but not by the database.</summary>
    private const int ReferenceDataCap = 500;

    private readonly FolioDbContext _db;

    public TagRepository(FolioDbContext db) => _db = db;

    public Task<Tag?> GetById(TagId id, CancellationToken ct) =>
        _db.Tags.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<Tag>> GetByIds(IReadOnlyList<TagId> ids, CancellationToken ct) =>
        await _db.Tags.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync(ct);

    public async Task<IReadOnlyList<Tag>> List(CancellationToken ct) =>
        await _db.Tags.AsNoTracking().OrderBy(t => t.Name).Take(ReferenceDataCap).ToListAsync(ct);

    public Task<bool> SlugExists(string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult(false);
        return _db.Tags.AnyAsync(t => t.Slug == parsed.Value, ct);
    }

    public void Add(Tag tag) => _db.Tags.Add(tag);
    public void Remove(Tag tag) => _db.Tags.Remove(tag);
}
