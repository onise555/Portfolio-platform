using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Application.Abstractions;

public interface IToolRepository
{
    Task<Tool?> GetById(ToolId id, CancellationToken ct);
    Task<IReadOnlyList<Tool>> List(CancellationToken ct);
    Task<bool> NameExists(string name, CancellationToken ct);
    void Add(Tool tool);
    void Remove(Tool tool);
}
