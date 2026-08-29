using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Application.Abstractions;

public interface ITechnologyRepository
{
    Task<Technology?> GetById(TechnologyId id, CancellationToken ct);
    Task<IReadOnlyList<Technology>> GetByIds(IReadOnlyList<TechnologyId> ids, CancellationToken ct);
    Task<IReadOnlyList<Technology>> List(CancellationToken ct);
    Task<bool> NameExists(string name, CancellationToken ct);
    void Add(Technology technology);
    void Remove(Technology technology);
}
