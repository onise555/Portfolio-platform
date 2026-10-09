using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Common;

/// <summary>
/// The Skills section stores technology ids, not names — one source of truth, renameable in
/// one place. Read models resolve the names once per request rather than per skill.
/// </summary>
public static class TechnologyNames
{
    public static Task<IReadOnlyDictionary<Guid, string>> For(
        ITechnologyRepository technologies, Portfolio portfolio, CancellationToken ct) =>
        For(technologies, portfolio.Skills.Select(s => s.Technology), ct);

    /// <summary>
    /// Every id given, named in one read. A page that prints the skills and the stacks of the
    /// pieces asks for both at once: a stack can name a technology no skill does, and a lookup
    /// built from the skills alone printed such a technology as its id.
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, string>> For(
        ITechnologyRepository technologies, IEnumerable<TechnologyId> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0) return new Dictionary<Guid, string>();

        var found = await technologies.GetByIds(wanted, ct);
        return found.ToDictionary(t => t.Id.Value, t => t.Name);
    }
}
