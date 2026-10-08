using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class ToolRepository : IToolRepository
{
    /// <summary>A hard ceiling on reference reads: bounded by nature, but not by the database.</summary>
    private const int ReferenceDataCap = 500;

    private readonly FolioDbContext _db;

    public ToolRepository(FolioDbContext db) => _db = db;

    public Task<Tool?> GetById(ToolId id, CancellationToken ct) =>
        _db.Tools.FirstOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<Tool>> List(CancellationToken ct) =>
        await _db.Tools.AsNoTracking().OrderBy(t => t.Order).ThenBy(t => t.Name).Take(ReferenceDataCap).ToListAsync(ct);

    public Task<bool> SlugExists(string slug, CancellationToken ct)

    {

        // Parsed rather than compared as text: something that is not a slug is not

        // in the table, and answering that without a round trip is the same answer.

        var parsed = Slug.Create(slug);

        if (parsed.IsFailure) return Task.FromResult(false);

        return _db.Tools.AnyAsync(x => x.Slug == parsed.Value, ct);

    }


    public Task<bool> NameExists(string name, CancellationToken ct) =>
        _db.Tools.AnyAsync(t => t.Name == name, ct);

    public void Add(Tool tool) => _db.Tools.Add(tool);
    public void Remove(Tool tool) => _db.Tools.Remove(tool);
}
