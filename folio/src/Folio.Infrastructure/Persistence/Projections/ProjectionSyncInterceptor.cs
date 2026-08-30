using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Folio.Infrastructure.Persistence.Projections;

/// <summary>
/// Rewrites a work item's projection rows from its JSON during the same <c>SaveChanges</c> call,
/// so the derived tables and the aggregate commit or fail together.
///
/// <para>An interceptor rather than a call in the repository, for the reason that keeps recurring
/// in this codebase: anything a caller has to remember is eventually forgotten, and the failure
/// here is silent. A forgotten sync does not throw; it leaves a work item that no longer appears
/// under the discipline it was just filed under, and nothing says so.</para>
///
/// <para>The rows are diffed rather than deleted and re-inserted. Rewriting every row on every
/// save would churn the tables for edits that touched nothing here - a title change, a new
/// block - and would make the audit of what actually changed useless.</para>
/// </summary>
public sealed class ProjectionSyncInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        Sync(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Sync(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <summary>
    /// Reads synchronously on both paths on purpose. The alternative - projecting only from the
    /// async path - would mean a synchronous <c>SaveChanges</c> silently wrote no projections,
    /// which is exactly the quiet inconsistency this class exists to prevent. The read is by
    /// primary-key prefix for one work item and returns a handful of rows.
    /// </summary>
    private static void Sync(DbContext? context)
    {
        if (context is null) return;

        var touched = context.ChangeTracker.Entries<WorkItem>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .ToList();

        foreach (var entry in touched)
        {
            var item = entry.Entity;
            var id = item.Id;

            // An item being inserted has no rows yet, so the query is skipped entirely: the
            // common write path costs nothing beyond the inserts it was always going to do.
            var isNew = entry.State == EntityState.Added;

            Reconcile(
                context,
                isNew ? new() : context.Set<WorkItemFacetRow>().Where(r => r.WorkItemId == id).ToList(),
                item.Facets.Select(f => f.Kind).ToHashSet(),
                r => r.Kind, k => new WorkItemFacetRow { WorkItemId = id, Kind = k });

            Reconcile(
                context,
                isNew ? new() : context.Set<WorkItemDisciplineRow>().Where(r => r.WorkItemId == id).ToList(),
                item.Disciplines.ToHashSet(),
                r => r.DisciplineId, d => new WorkItemDisciplineRow { WorkItemId = id, DisciplineId = d });

            Reconcile(
                context,
                isNew ? new() : context.Set<WorkItemTagRow>().Where(r => r.WorkItemId == id).ToList(),
                item.Tags.ToHashSet(),
                r => r.TagId, t => new WorkItemTagRow { WorkItemId = id, TagId = t });

            Reconcile(
                context,
                isNew ? new() : context.Set<WorkItemTechnologyRow>().Where(r => r.WorkItemId == id).ToList(),
                TechnologiesOf(item),
                r => r.TechnologyId, t => new WorkItemTechnologyRow { WorkItemId = id, TechnologyId = t });

            Reconcile(
                context,
                isNew ? new() : context.Set<WorkItemToolRow>().Where(r => r.WorkItemId == id).ToList(),
                ToolsOf(item),
                r => r.ToolId, t => new WorkItemToolRow { WorkItemId = id, ToolId = t });
        }
    }

    /// <summary>
    /// Technologies reachable from an item. Only the code facet carries them today; the method
    /// exists so that a facet which starts carrying them is added in one place rather than found
    /// missing by a stale filter months later.
    /// </summary>
    private static HashSet<TechnologyId> TechnologiesOf(WorkItem item) =>
        item.Facet<CodeFacet>()?.TechStack.ToHashSet() ?? new HashSet<TechnologyId>();

    private static HashSet<ToolId> ToolsOf(WorkItem item)
    {
        var tools = new HashSet<ToolId>();

        if (item.Facet<FilmFacet>() is { } film) tools.UnionWith(film.Tools);
        if (item.Facet<DesignFacet>() is { } design) tools.UnionWith(design.Tools);

        return tools;
    }

    private static void Reconcile<TRow, TKey>(
        DbContext context,
        List<TRow> existing,
        HashSet<TKey> desired,
        Func<TRow, TKey> keyOf,
        Func<TKey, TRow> make)
        where TRow : class
    {
        foreach (var row in existing.Where(r => !desired.Contains(keyOf(r))))
            context.Set<TRow>().Remove(row);

        var present = existing.Select(keyOf).ToHashSet();

        foreach (var key in desired.Where(k => !present.Contains(k)))
            context.Set<TRow>().Add(make(key));
    }
}
