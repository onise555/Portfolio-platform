using Folio.Domain.Work;
using Folio.Infrastructure.Persistence.Projections;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// For <b>every</b> work item in the database, the projection rows say exactly what the JSON says.
///
/// <para>This is the guardrail the architecture document asks for, and it is a different check
/// from <c>ProjectionTests</c>. That suite proves the interceptor works on the items it builds;
/// this one proves nothing has drifted on any item at all, including ones written by tests that
/// never thought about projections. The failure it exists to catch is silent by construction: the
/// JSON stays correct, so every read of the aggregate looks right, while a filtered query quietly
/// stops returning the item.</para>
///
/// <para>Both directions are checked. A projection row with no matching JSON entry is as wrong as
/// a JSON entry with no row - the first shows an item under a tag it does not have, the second
/// hides it from a tag it does.</para>
/// </summary>
public static class ProjectionParityTests
{
    public static async Task Run(SqliteHarness harness)
    {
        Check.Section("Projections / every work item agrees with its own JSON");

        await using var db = harness.NewContext();

        // The bin included. A piece in the bin keeps its projection rows - restoring it must put
        // it back in every filter it was in - so leaving it out read its rows as orphans, and left
        // its own parity unchecked.
        var items = await db.WorkItems.AsNoTracking().IgnoreQueryFilters().ToListAsync();

        // A suite that ran this against an empty table would pass while proving nothing, so the
        // population is asserted before the parity is.
        Check.True(items.Count > 0,
            $"there are work items to check ({items.Count})");

        var facetRows = await db.Set<WorkItemFacetRow>().AsNoTracking().ToListAsync();
        var disciplineRows = await db.Set<WorkItemDisciplineRow>().AsNoTracking().ToListAsync();
        var tagRows = await db.Set<WorkItemTagRow>().AsNoTracking().ToListAsync();
        var technologyRows = await db.Set<WorkItemTechnologyRow>().AsNoTracking().ToListAsync();
        var toolRows = await db.Set<WorkItemToolRow>().AsNoTracking().ToListAsync();

        var drift = new List<string>();

        foreach (var item in items)
        {
            Compare(drift, item, "facets",
                item.Facets.Select(f => f.Kind.ToString()),
                facetRows.Where(r => r.WorkItemId == item.Id).Select(r => r.Kind.ToString()));

            // Asked of the interceptor, like technologies and tools: the projected set is every
            // discipline the item references, which is more than the list it is filed under.
            Compare(drift, item, "disciplines",
                ProjectionSyncInterceptor.DisciplinesOf(item).Select(d => d.Value.ToString()),
                disciplineRows.Where(r => r.WorkItemId == item.Id).Select(r => r.DisciplineId.Value.ToString()));

            Compare(drift, item, "tags",
                item.Tags.Select(t => t.Value.ToString()),
                tagRows.Where(r => r.WorkItemId == item.Id).Select(r => r.TagId.Value.ToString()));

            // Asked of the interceptor itself rather than restated here. A test that repeated the
            // rule would disagree with the code whenever the rule changed, and would report that
            // as drift - making the one signal this guardrail exists to give untrustworthy.
            Compare(drift, item, "technologies",
                ProjectionSyncInterceptor.TechnologiesOf(item).Select(t => t.Value.ToString()),
                technologyRows.Where(r => r.WorkItemId == item.Id).Select(r => r.TechnologyId.Value.ToString()));

            Compare(drift, item, "tools",
                ProjectionSyncInterceptor.ToolsOf(item).Select(t => t.Value.ToString()),
                toolRows.Where(r => r.WorkItemId == item.Id).Select(r => r.ToolId.Value.ToString()));
        }

        Check.True(drift.Count == 0,
            drift.Count == 0
                ? $"all {items.Count} work items match their projections in both directions"
                : "these projections disagree with their JSON - " + string.Join("; ", drift.Take(6)));

        // An orphan row would survive its work item and keep answering filtered queries for
        // something that no longer exists. The cascade is meant to make this impossible.
        var ids = items.Select(i => i.Id).ToHashSet();
        var orphans =
            facetRows.Count(r => !ids.Contains(r.WorkItemId))
            + disciplineRows.Count(r => !ids.Contains(r.WorkItemId))
            + tagRows.Count(r => !ids.Contains(r.WorkItemId))
            + technologyRows.Count(r => !ids.Contains(r.WorkItemId))
            + toolRows.Count(r => !ids.Contains(r.WorkItemId));

        Check.True(orphans == 0,
            orphans == 0
                ? "no projection row outlived the work item it describes"
                : $"{orphans} projection row(s) point at a work item that no longer exists");
    }

    private static void Compare(
        List<string> drift, WorkItem item, string what,
        IEnumerable<string> fromJson, IEnumerable<string> fromProjection)
    {
        var expected = fromJson.ToHashSet(StringComparer.Ordinal);
        var actual = fromProjection.ToHashSet(StringComparer.Ordinal);

        if (expected.SetEquals(actual)) return;

        var missing = expected.Except(actual).ToList();
        var extra = actual.Except(expected).ToList();

        drift.Add(
            $"{item.Title} {what}: {missing.Count} in JSON with no row, {extra.Count} rows with no JSON");
    }
}
