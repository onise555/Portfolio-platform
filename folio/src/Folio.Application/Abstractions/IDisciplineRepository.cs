using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Application.Abstractions;

public interface IDisciplineRepository
{
    Task<Discipline?> GetById(DisciplineId id, CancellationToken ct);
    Task<IReadOnlyList<Discipline>> GetByIds(IReadOnlyList<DisciplineId> ids, CancellationToken ct);
    Task<IReadOnlyList<Discipline>> List(CancellationToken ct);
    Task<bool> NameExists(string name, CancellationToken ct);
    Task<bool> SlugExists(string slug, CancellationToken ct);
    void Add(Discipline discipline);
    void Remove(Discipline discipline);
}
