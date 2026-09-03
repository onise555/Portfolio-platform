using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Application.Abstractions;

public interface ITechnologyRepository
{
    Task<Technology?> GetById(TechnologyId id, CancellationToken ct);
    Task<IReadOnlyList<Technology>> GetByIds(IReadOnlyList<TechnologyId> ids, CancellationToken ct);
    Task<IReadOnlyList<Technology>> List(CancellationToken ct);
    Task<bool> NameExists(string name, CancellationToken ct);
    /// <summary>
    /// Whether the address is taken. The database enforces it with a unique index either way;
    /// this is what turns the enforcement into an answer rather than an exception.
    /// </summary>
    Task<bool> SlugExists(string slug, CancellationToken ct);
    void Add(Technology technology);
    void Remove(Technology technology);
}
