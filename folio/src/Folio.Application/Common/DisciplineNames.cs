using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Application.Common;

/// <summary>
/// Discipline ids to their names, in one query for a whole page.
///
/// <para>The same shape as <see cref="TechnologyNames"/> and for the same reason: a name per row
/// would be a query per row, which is the N+1 ARCHITECTURE 06's registry exists to keep out.</para>
/// </summary>
public static class DisciplineNames
{
    public static async Task<IReadOnlyDictionary<DisciplineId, string>> For(
        IDisciplineRepository disciplines, IEnumerable<DisciplineId> wanted, CancellationToken ct)
    {
        var ids = wanted.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<DisciplineId, string>();

        var found = await disciplines.GetByIds(ids, ct);
        return found.ToDictionary(d => d.Id, d => d.Name);
    }
}
