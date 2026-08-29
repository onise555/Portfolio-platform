using Folio.Application.Abstractions;
using Folio.Domain.Portfolios;

namespace Folio.Application.Common;

/// <summary>
/// The Skills section stores technology ids, not names — one source of truth, renameable in
/// one place. Read models resolve the names once per request rather than per skill.
/// </summary>
public static class TechnologyNames
{
    public static async Task<IReadOnlyDictionary<Guid, string>> For(
        ITechnologyRepository technologies, Portfolio portfolio, CancellationToken ct)
    {
        var ids = portfolio.Skills.Select(s => s.Technology).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, string>();

        var found = await technologies.GetByIds(ids, ct);
        return found.ToDictionary(t => t.Id.Value, t => t.Name);
    }
}
