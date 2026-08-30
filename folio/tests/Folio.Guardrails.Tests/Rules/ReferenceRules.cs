using System.Collections;
using System.Reflection;
using Folio.Domain.Common;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;

namespace Folio.Guardrails;

/// <summary>
/// Every place the domain can hold a reference is one the delete guard actually counts.
///
/// <para>Aggregates reference each other by identity, so the database has no foreign key to stop
/// a delete that orphans something. <c>ReferenceGuard</c> is the only thing standing there, and
/// its failure mode is silence: the delete succeeds, the 409 never fires, and the damage appears
/// months later as a blank frame in a storyboard.</para>
///
/// <para>Before facets there were three places an id could hide and the list could be held in a
/// head. There are now twenty-six, spread across seven facets and their nested panels and steps,
/// and the next facet will add more. So the list is not held in a head: this walks the domain
/// assembly for every property typed as one of the referenced ids, and fails naming any site the
/// guard has not declared. Adding <c>Poster</c> to a facet breaks this test on the same commit,
/// which is the only moment anyone is looking.</para>
///
/// <para>It fails in the other direction too. A declared site that no longer exists means the
/// guard is counting something the domain removed, which is how a list quietly becomes fiction.</para>
/// </summary>
public static class ReferenceRules
{
    private static readonly HashSet<Type> Referenced = new()
    {
        typeof(MediaId), typeof(TechnologyId), typeof(ToolId),
        typeof(TagId), typeof(DisciplineId)
    };

    public static void Run()
    {
        Check.Section("References / the delete guard sees every reference the domain can hold");

        var found = Sites(typeof(AggregateRoot<>).Assembly);
        var declared = ReferenceGuard.CoveredSites;

        Check.True(found.Count > 0, $"the domain was walked and reports {found.Count} reference sites");

        var uncounted = found.Except(declared).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Check.True(uncounted.Count == 0,
            uncounted.Count == 0
                ? "every reference the domain can hold is counted before a delete"
                : $"these references are never counted, so deleting the target would orphan them - "
                  + string.Join(", ", uncounted));

        var stale = declared.Except(found).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Check.True(stale.Count == 0,
            stale.Count == 0
                ? "the guard declares no reference site that the domain no longer has"
                : $"the guard counts references that no longer exist - {string.Join(", ", stale)}");
    }

    /// <summary>
    /// Every public property on a public domain type whose value is a referenced id, or a
    /// collection of them. Nullability is irrelevant here: <c>MediaId?</c> holds a reference
    /// exactly as much as <c>MediaId</c> does.
    /// </summary>
    private static HashSet<string> Sites(Assembly domain) =>
        domain.GetTypes()
            .Where(t => t.IsPublic && !t.IsEnum && !t.IsInterface)
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.DeclaringType == t)
                .Where(p => Holds(p.PropertyType))
                .Select(p => $"{t.Name}.{p.Name}"))
            .ToHashSet(StringComparer.Ordinal);

    private static bool Holds(Type type)
    {
        var bare = Nullable.GetUnderlyingType(type) ?? type;

        if (Referenced.Contains(bare)) return true;

        // A collection of ids: IReadOnlyList<MediaId> and anything else enumerable over one.
        if (!typeof(IEnumerable).IsAssignableFrom(bare) || bare == typeof(string)) return false;

        return bare.IsGenericType && bare.GetGenericArguments().Any(Referenced.Contains);
    }
}
