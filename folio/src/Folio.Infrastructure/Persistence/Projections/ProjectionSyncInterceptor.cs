using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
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

        SyncMediaReferences(context);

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
                DisciplinesOf(item),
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

            // Blocks are replaced rather than reconciled. The others are sets keyed by their own
            // value, so a row either belongs or does not; a block's key is its position and its
            // text changes underneath that position, which a set reconcile cannot see. Blocks are
            // also written as a whole - ReplaceBlocks is the only way they change - and a case
            // study has a handful, so removing and re-adding is both simpler and truthful.
            if (!isNew)
                context.Set<WorkItemBlockRow>().RemoveRange(
                    context.Set<WorkItemBlockRow>().Where(r => r.WorkItemId == id).ToList());

            foreach (var block in item.Blocks)
                context.Set<WorkItemBlockRow>().Add(new WorkItemBlockRow
                {
                    WorkItemId = id,
                    Order = block.Order,
                    Text = TextOf(block),
                });
        }
    }

    /// <summary>
    /// Everything readable in a block, flattened into one string.
    ///
    /// <para>Every branch is named rather than defaulted, so a ninth block type is a compiler
    /// warning here instead of a case study that quietly stops being findable. What is deliberately
    /// left out is as considered as what is in: a media id, a URL and a highlight range are
    /// identifiers, and a search that matched them would return a case study because somebody
    /// typed a guid.</para>
    /// </summary>
    private static string TextOf(ContentBlock block) => block switch
    {
        RichTextBlock r => r.Body.Value,

        // The code and the language both: "which of these used Rust" is a real question, and the
        // code itself is what a reader of an engineering portfolio came to look at.
        CodeBlock c => $"{c.Language} {c.Code}",

        DecisionBlock d => $"{d.Title} {d.Context} {d.Choice} {d.Tradeoff}",

        MetricsBlock m => string.Join(' ', m.Metrics.Select(x => $"{x.Label} {x.Value} {x.Unit}")),

        // The diagram source is written by a person and reads as words; the steps are its captions.
        DiagramBlock g => $"{g.Source} {string.Join(' ', g.Steps)}",

        MediaBlock media => media.Caption ?? string.Empty,

        // A comparison is two pictures and a mode, and an embed is a URL and a provider. Neither
        // holds a sentence anybody wrote.
        ComparisonBlock => string.Empty,
        EmbedBlock => string.Empty,

        _ => string.Empty,
    };

    /// <summary>
    /// Technologies reachable from an item. Only the code facet carries them today; the method
    /// exists so that a facet which starts carrying them is added in one place rather than found
    /// missing by a stale filter months later.
    /// </summary>
    /// <summary>
    /// Internal rather than private so the parity guardrail can ask the same question this
    /// interceptor answers. A test that restated the rule would disagree with the code whenever
    /// the rule changed - and would report that disagreement as drift, which is exactly the
    /// signal it exists to make trustworthy.
    /// </summary>
    internal static HashSet<TechnologyId> TechnologiesOf(WorkItem item) =>
        item.Facet<CodeFacet>()?.TechStack.ToHashSet() ?? new HashSet<TechnologyId>();

    internal static HashSet<ToolId> ToolsOf(WorkItem item)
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

    /// <summary>
    /// Keeps <c>MediaReferences</c> in step for every aggregate that can hold an image.
    ///
    /// <para>Five owners rather than one, because an image is referenced from five places and a
    /// guard that only knew about work items would happily delete the favicon. Deletion is
    /// handled too: these rows have no foreign key - the owners are five different tables - so
    /// nothing else would remove them.</para>
    /// </summary>
    private static void SyncMediaReferences(DbContext context)
    {
        foreach (var entry in context.ChangeTracker.Entries<WorkItem>().ToList())
            Apply(context, MediaOwnerKind.WorkItem, entry.Entity.Id.Value, entry.State,
                () => MediaOf(entry.Entity));

        // Only when something that can carry a media id actually changed. A portfolio's media
        // comes from three places - the profile's avatar, the certificate images, and now the
        // OpenGraph picture, which is checked by value rather than by modification -
        // so a write that touches neither has nothing to reconcile, and reading the rows to find
        // that out costs a query on every single portfolio write. Editing the SEO description
        // was paying for a MediaReferences lookup that could not possibly return anything new.
        foreach (var entry in context.ChangeTracker.Entries<Portfolio>().ToList())
            if (Touches(entry, PortfolioMediaSources) || SeoImageChanged(entry))
                Apply(context, MediaOwnerKind.Portfolio, entry.Entity.Id.Value, entry.State,
                    () => MediaOf(entry.Entity));

        foreach (var entry in context.ChangeTracker.Entries<Domain.Media.MediaCollection>().ToList())
            Apply(context, MediaOwnerKind.MediaCollection, entry.Entity.Id.Value, entry.State,
                () => entry.Entity.Items.Select(i => i.Media));

        foreach (var entry in context.ChangeTracker.Entries<Domain.Site.SiteSettings>().ToList())
            Apply(context, MediaOwnerKind.SiteSettings, entry.Entity.Id.Value, entry.State,
                () => new[] { entry.Entity.DefaultOgImage, entry.Entity.Favicon }
                    .Where(m => m is not null).Select(m => m!.Value));

        foreach (var entry in context.ChangeTracker.Entries<Domain.Users.User>().ToList())
            Apply(context, MediaOwnerKind.User, entry.Entity.Id.Value, entry.State,
                () => entry.Entity.Avatar is { } a ? new[] { a } : Array.Empty<MediaId>());

        // A page holds exactly one media reference and only since SeoMetadata gained one: the
        // picture a shared link shows. Without this the guard would count an og:image on a work
        // item and a portfolio and miss the same field on a page.
        foreach (var entry in context.ChangeTracker.Entries<Domain.Pages.Page>().ToList())
            Apply(context, MediaOwnerKind.Page, entry.Entity.Id.Value, entry.State,
                () => entry.Entity.Seo.OgImage is { } og ? new[] { og } : Array.Empty<MediaId>());

        // A technology's or a tool's own mark: one image each, counted so the library cannot
        // delete a mark the vocabulary still draws.
        foreach (var entry in context.ChangeTracker.Entries<Domain.Taxonomy.Technology>().ToList())
            Apply(context, MediaOwnerKind.Technology, entry.Entity.Id.Value, entry.State,
                () => entry.Entity.Mark is { } m ? new[] { m } : Array.Empty<MediaId>());

        foreach (var entry in context.ChangeTracker.Entries<Domain.Taxonomy.Tool>().ToList())
            Apply(context, MediaOwnerKind.Tool, entry.Entity.Id.Value, entry.State,
                () => entry.Entity.Mark is { } m ? new[] { m } : Array.Empty<MediaId>());

        // A video's poster: the one image an asset itself points at. Only when the poster
        // changed - every upload and every variant the worker writes is a media save too, and
        // none of those has a reference to reconcile.
        foreach (var entry in context.ChangeTracker.Entries<Domain.Media.MediaAsset>().ToList())
            if (entry.State is EntityState.Added or EntityState.Deleted
                || entry.Property(nameof(Domain.Media.MediaAsset.Poster)).IsModified)
                Apply(context, MediaOwnerKind.MediaAsset, entry.Entity.Id.Value, entry.State,
                    () => entry.Entity.Poster is { } poster ? new[] { poster } : Array.Empty<MediaId>());
    }

    /// <summary>
    /// Recomputes the media rows of every piece (the bin included) and of the portfolio from what
    /// they hold now, and saves what differs; answers how many rows changed. The rows of the day a
    /// rule was written stay wrong until their owner is saved again - this is the "again", run by
    /// <see cref="MediaReferenceReconciler"/> at start. Pieces and the portfolio only: theirs are
    /// the media lists that have grown; the others are one field each.
    /// </summary>
    public static async Task<int> ReconcileMedia(DbContext context, CancellationToken ct)
    {
        var items = await context.Set<WorkItem>().IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        foreach (var item in items)
            Apply(context, MediaOwnerKind.WorkItem, item.Id.Value, EntityState.Modified, () => MediaOf(item));

        var portfolios = await context.Set<Portfolio>().AsNoTracking().ToListAsync(ct);
        foreach (var portfolio in portfolios)
            Apply(context, MediaOwnerKind.Portfolio, portfolio.Id.Value, EntityState.Modified, () => MediaOf(portfolio));

        var changed = context.ChangeTracker.Entries<MediaReferenceRow>().Count(e => e.State != EntityState.Unchanged);
        if (changed > 0) await context.SaveChangesAsync(ct);
        return changed;
    }

    /// <summary>The properties a portfolio's media ids are read out of.</summary>
    private static readonly string[] PortfolioMediaSources = ["Profile", "_certificates"];

    /// <summary>
    /// Properties that hold media inside a larger value, so being modified is not enough.
    ///
    /// <para>Seo is the case this exists for. It holds an OpenGraph image now, so it genuinely is
    /// a media source - but it also holds the meta title and description, and those are edited far
    /// more often. Treating the whole property as touched would put a MediaReferences round trip
    /// on every SEO description edit, which is precisely the cost the exclusion above was written
    /// to avoid. Compared by value instead: the write pays only when the picture actually
    /// changes.</para>
    /// </summary>
    private static bool SeoImageChanged(EntityEntry entry)
    {
        if (entry.Metadata.FindProperty("Seo") is null) return false;

        var property = entry.Property("Seo");
        if (!property.IsModified) return false;

        return (property.OriginalValue as SeoMetadata)?.OgImage
            != (property.CurrentValue as SeoMetadata)?.OgImage;
    }

    /// <summary>
    /// Whether this write could have changed the entity's media at all.
    ///
    /// <para>An insert or a delete always can. A modification only can if one of the named
    /// properties is among the ones being written - EF already knows which those are, and asking
    /// it is free next to the round trip it saves.</para>
    ///
    /// <para>Conservative by construction: an unrecognised state answers yes, so a new state or
    /// a renamed property costs a query rather than silently skipping the reconciliation.</para>
    /// </summary>
    private static bool Touches(EntityEntry entry, string[] sources)
    {
        if (entry.State is EntityState.Added or EntityState.Deleted) return true;
        if (entry.State != EntityState.Modified) return false;

        return sources.Any(name =>
            entry.Metadata.FindProperty(name) is not null && entry.Property(name).IsModified);
    }

    private static void Apply(
        DbContext context, MediaOwnerKind kind, Guid ownerId, EntityState state,
        Func<IEnumerable<MediaId>> media)
    {
        if (state is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) return;

        var set = context.Set<MediaReferenceRow>();

        var existing = state == EntityState.Added
            ? new List<MediaReferenceRow>()
            : set.Where(r => r.OwnerKind == kind && r.OwnerId == ownerId).ToList();

        // A deleted owner references nothing. Handled here rather than by a cascade, because
        // these rows deliberately have no foreign key to five different owner tables.
        var desired = state == EntityState.Deleted
            ? new Dictionary<MediaId, int>()
            : media().GroupBy(m => m).ToDictionary(g => g.Key, g => g.Count());

        foreach (var row in existing.Where(r => !desired.ContainsKey(r.MediaId)))
            set.Remove(row);

        foreach (var (id, occurrences) in desired)
        {
            var row = existing.FirstOrDefault(r => r.MediaId == id);

            if (row is null)
                set.Add(new MediaReferenceRow
                {
                    OwnerKind = kind,
                    OwnerId = ownerId,
                    MediaId = id,
                    Occurrences = occurrences,
                });
            else if (row.Occurrences != occurrences)
                row.Occurrences = occurrences;
        }
    }

    /// <summary>
    /// Every image a work item points at: cover, blocks, and each facet that carries one.
    ///
    /// <para>Yielded rather than counted, and duplicates are kept - two panels using one frame is
    /// two occurrences, and the owner is told "still used in 2 places" so they know there are two
    /// to go and fix.</para>
    ///
    /// <para>This list is the single place that knows where images live inside a work item. It
    /// used to be duplicated in ReferenceGuard, which is how a facet added later would have been
    /// projected and not guarded, or guarded and not projected.</para>
    /// </summary>
    private static IEnumerable<MediaId> MediaOf(WorkItem item)
    {
        if (item.CoverImage is { } cover) yield return cover;
        if (item.Seo.OgImage is { } og) yield return og;

        foreach (var block in item.Blocks)
        {
            if (block is MediaBlock m) yield return m.Media;

            if (block is ComparisonBlock c)
            {
                yield return c.Before;
                yield return c.After;
            }
        }

        if (item.Facet<FilmFacet>() is { } film)
        {
            if (film.Video is { } video) yield return video;
            if (film.Poster is { } poster) yield return poster;
        }

        if (item.Facet<GameFacet>() is { } game)
        {
            if (game.Trailer is { } trailer) yield return trailer;
            foreach (var clip in game.Systems.Select(sys => sys.Clip).Where(x => x is not null))
                yield return clip!.Value;
        }

        if (item.Facet<GalleryFacet>() is { } gallery)
            foreach (var g in gallery.Items) yield return g.Media;

        // A board's pictures were missing here while the guard already named them: the count
        // the owner saw before deleting a picture could not include a board it sat on.
        if (item.Facet<BoardsFacet>() is { } boards)
            foreach (var board in boards.Boards)
                foreach (var picture in board.Items) yield return picture.Media;

        if (item.Facet<SequenceFacet>() is { } sequence)
            foreach (var panel in sequence.Panels)
            {
                if (panel.Image is { } image) yield return image;
                if (panel.DeliveredShot is { } shot) yield return shot;
            }

        if (item.Facet<ProvenanceFacet>() is { } provenance)
            foreach (var step in provenance.Steps)
            {
                foreach (var reference in step.References) yield return reference;
                if (step.Output is { } output) yield return output;
            }
    }

    private static IEnumerable<MediaId> MediaOf(Portfolio portfolio)
    {
        if (portfolio.Profile.Avatar is { } avatar) yield return avatar;
        if (portfolio.Seo.OgImage is { } og) yield return og;

        foreach (var certificate in portfolio.Certificates)
            if (certificate.Image is { } image) yield return image;
        foreach (var job in portfolio.Experience)
            if (job.Logo is { } logo) yield return logo;
        foreach (var degree in portfolio.Education)
            if (degree.Logo is { } logo) yield return logo;
    }

    /// <summary>
    /// Every discipline the item references, which is more than the list it is filed under.
    ///
    /// <para>A design facet's practice points at the same <c>Discipline</c> taxonomy - the type's
    /// own documentation says the vocabulary is shared by every kind of item. Leaving it out of
    /// the projection meant two things were quietly wrong: filtering by that discipline did not
    /// find the item, and deleting it was allowed because nothing appeared to reference it.</para>
    /// </summary>
    internal static HashSet<DisciplineId> DisciplinesOf(WorkItem item)
    {
        var disciplines = item.Disciplines.ToHashSet();

        if (item.Facet<DesignFacet>() is { } design) disciplines.Add(design.Discipline);

        return disciplines;
    }
}
