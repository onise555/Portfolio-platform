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

/// <summary>
/// The words in one content block, so a case study can be found by what it says.
///
/// <para>Search reached the title, the summary and the taxonomy, and never the writing. The
/// bodies live in <c>BlocksJson</c>, and a JSON column is one opaque string to a SQL LIKE - so
/// the deepest thing in the portfolio, the part somebody spent a week on, was the one part
/// nobody could search. This is the sixth projection and it exists for exactly the reason the
/// other five do: what has to be filtered in SQL cannot stay inside a document.</para>
///
/// <para>One row per block rather than one per item, because that is what the block list already
/// is - and because a hit can later say which block it was found in without this table changing
/// shape.</para>
/// </summary>
public sealed class WorkItemBlockRow
{
    public WorkItemId WorkItemId { get; set; }

    public int Order { get; set; }

    /// <summary>Everything readable in the block, flattened. Never null; empty when a block carries no words.</summary>
    public string Text { get; set; } = string.Empty;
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

/// <summary>Which aggregate a media reference was found in.</summary>
/// <summary>
/// Which aggregate a media reference was found in.
///
/// <para><c>Page</c> joined the list when SeoMetadata gained an OpenGraph image: a page had no
/// media before, and now the picture a shared link shows can live on one.</para>
/// </summary>
public enum MediaOwnerKind { WorkItem, Portfolio, MediaCollection, SiteSettings, User, Page, Technology, Tool, MediaAsset }

/// <summary>
/// One aggregate's use of one image, with how many times it uses it.
///
/// <para>The other five projections exist so a work item can be filtered in SQL. This one exists
/// for a different reason: <c>ReferenceGuard</c> had to load every work item, portfolio,
/// collection and settings row into memory to answer "can this image be deleted", because almost
/// every reference to it lives inside a JSON column. The guard's own comment said the fix was a
/// join table. This is it.</para>
///
/// <para><see cref="Occurrences"/> rather than one row per use: the number is shown to the owner
/// as "still used in N places", and two panels using one frame really is two places to go and
/// fix - but they are one row to maintain.</para>
/// </summary>
public sealed class MediaReferenceRow
{
    public MediaOwnerKind OwnerKind { get; set; }
    public Guid OwnerId { get; set; }
    public MediaId MediaId { get; set; }
    public int Occurrences { get; set; }
}
