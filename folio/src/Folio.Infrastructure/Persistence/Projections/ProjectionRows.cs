using Folio.Domain.Common;
using Folio.Domain.Work.Facets;

namespace Folio.Infrastructure.Persistence.Projections;

/// <summary>
/// Derived rows that exist so the database can answer questions the JSON columns cannot.
///
/// <para>A work item's facets, tags, technologies, tools and disciplines all live inside JSON,
/// which is the right home for them: they are part of one aggregate, they are read together, and
/// ADR-4 rehydrates them through their factories. What JSON cannot do is be filtered in SQL.
/// Under the TPH hierarchy the list page filtered on a <c>Kind</c> column; with facets there is no
/// such column, and "show me the work that has a game facet" would become a full table scan
/// followed by an in-memory filter.</para>
///
/// <para>So the JSON stays the source of truth and these tables are written from it on every
/// save, by <see cref="ProjectionSyncInterceptor"/>. Nothing reads them except queries, nothing
/// writes them except that interceptor, and a row that disagrees with the JSON is a bug in one
/// place rather than a second truth to reconcile.</para>
///
/// <para>Five near-identical types rather than one generic one: EF maps a CLR type to a table, so
/// each table needs its own. The repetition is the price of the mapping, and it is small.</para>
/// </summary>
public sealed class WorkItemFacetRow
{
    public WorkItemId WorkItemId { get; set; }
    public FacetKind Kind { get; set; }
}

public sealed class WorkItemDisciplineRow
{
    public WorkItemId WorkItemId { get; set; }
    public DisciplineId DisciplineId { get; set; }
}

public sealed class WorkItemTagRow
{
    public WorkItemId WorkItemId { get; set; }
    public TagId TagId { get; set; }
}

public sealed class WorkItemTechnologyRow
{
    public WorkItemId WorkItemId { get; set; }
    public TechnologyId TechnologyId { get; set; }
}

public sealed class WorkItemToolRow
{
    public WorkItemId WorkItemId { get; set; }
    public ToolId ToolId { get; set; }
}
