using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Persistence.Projections;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class WorkItemRepository : IWorkItemRepository
{
    private readonly FolioDbContext _db;

    public WorkItemRepository(FolioDbContext db) => _db = db;

    // Tracked: a command is about to mutate this aggregate.
    public Task<WorkItem?> GetById(WorkItemId id, CancellationToken ct) =>
        _db.WorkItems.FirstOrDefaultAsync(w => w.Id == id, ct);

    // Untracked: only ever read and projected.
    public Task<WorkItem?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult<WorkItem?>(null);
        return _db.WorkItems.AsNoTracking()
            .FirstOrDefaultAsync(w => w.PortfolioId == portfolioId && w.Slug == parsed.Value, ct);
    }

    public Task<bool> SlugExists(PortfolioId portfolioId, string slug, CancellationToken ct)
    {
        var parsed = Slug.Create(slug);
        if (parsed.IsFailure) return Task.FromResult(false);
        return _db.WorkItems.AnyAsync(w => w.PortfolioId == portfolioId && w.Slug == parsed.Value, ct);
    }

    public async Task<Page<WorkItemListRow>> ListByPortfolio(
        PortfolioId portfolioId, WorkFilter filter, bool publishedOnly, PageRequest page, CancellationToken ct,
        WorkListNarrowing? narrowing = null)
    {
        var query = Filtered(portfolioId, filter, publishedOnly);

        if (narrowing?.State is { } state) query = query.Where(w => w.State == state);
        if (!string.IsNullOrWhiteSpace(narrowing?.Text))
        {
            var pattern = LikePattern.Contains(narrowing.Text.Trim());
            query = query.Where(w => EF.Functions.Like(w.Title, pattern, LikePattern.Escaper)
                                     || EF.Functions.Like(w.Summary, pattern, LikePattern.Escaper));
        }

        var total = await query.CountAsync(ct);
        if (total == 0) return Page<WorkItemListRow>.Empty(page);

        // Projecting in SQL keeps the BlocksJson and FacetsJson columns out of the result set
        // entirely. Strongly-typed ids are selected as they are - unwrapping them inside the
        // expression tree would ask the provider to translate a value converter it cannot see
        // through.
        // Never-published pieces share a null PublishedAt, so they are ordered by when they were
        // made, newest first, then by title and id - otherwise two drafts swap places between
        // two reads of the same page and a paged list repeats one and skips another.
        // By the last change when the owner asks for it: what was worked on most recently first,
        // with the same tie-breaks so a page never repeats or skips a row.
        var ordered = narrowing?.Order == WorkListOrder.Updated
            ? query.OrderByDescending(w => EF.Property<DateTimeOffset>(w, TimestampInterceptor.UpdatedAt))
                .ThenByDescending(w => EF.Property<DateTimeOffset>(w, TimestampInterceptor.CreatedAt))
            : query.OrderByDescending(w => w.PublishedAt)
                .ThenByDescending(w => EF.Property<DateTimeOffset>(w, TimestampInterceptor.CreatedAt));
        var rows = await ordered
            .ThenBy(w => w.Title)
            .ThenBy(w => w.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(w => new
            {
                w.Id,
                w.Title,
                w.Summary,
                w.Slug,
                w.CoverImage,
                w.State,
                w.PublishedAt,
                w.Period,
                w.PrimaryLanguage,
                w.ScheduledPublishAt,
                w.Seo,
                w.ReadyAt,
                w.ReadyBy,
                UpdatedAt = EF.Property<DateTimeOffset>(w, TimestampInterceptor.UpdatedAt),

                // The facets, for the three facts a card says (WorkFacts). FacetsJson is small -
                // a handful of ids and short strings - where BlocksJson is the case study itself,
                // and keeping it out of this statement is what the comment above is about.
                Facets = EF.Property<List<WorkFacet>>(w, "_facets"),

                // The translations, so a card can be read in the language the visitor asked for.
                // Title and summary per language: as small as the facets, and nothing like blocks.
                Translations = EF.Property<List<Translation>>(w, "_translations"),

                // The cover, resolved in the same statement. A card used to carry the cover's id
                // alone, and a visitor cannot turn an id into a file: the media library is the
                // owner's and the file route is keyed by storage key. So the public page named its
                // images and could not show one.
                //
                // A correlated subquery rather than a second round trip with Contains, and not
                // only because it is one query fewer. EF 8 translates Contains on a parameter
                // list to json_each over a JSON array it serialises itself, and it writes the
                // Guids in lower case while SQLite stores them upper - so the IN matched nothing,
                // silently, and the covers came back null. Equality on the column goes through
                // the type mapping both sides and has no such seam.
                Cover = _db.MediaAssets
                    .Where(m => m.Id == w.CoverImage)
                    .Select(m => new
                    {
                        m.Id,
                        m.StorageKey,
                        m.AltText,
                        m.Width,
                        m.Height,
                        m.Placeholder,
                        // The renditions ride in the same column read, so a card can offer a
                        // srcset without a second request per cover.
                        Rendition = EF.Property<Folio.Domain.Media.MediaRendition>(m, "_rendition"),
                    })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        // A card shows which facets and disciplines an item has, and both live in projection
        // tables rather than in the row. Two set-based queries for the whole page, not one per
        // card: the alternative reads the JSON back for every row, which is the cost this list
        // was built to avoid.
        var ids = rows.Select(r => r.Id).ToList();

        var facets = (await _db.Set<WorkItemFacetRow>().AsNoTracking()
                .Where(r => ids.Contains(r.WorkItemId))
                .ToListAsync(ct))
            .GroupBy(r => r.WorkItemId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<FacetKind>)g.Select(r => r.Kind).ToList());

        var disciplines = (await _db.Set<WorkItemDisciplineRow>().AsNoTracking()
                .Where(r => ids.Contains(r.WorkItemId))
                .ToListAsync(ct))
            .GroupBy(r => r.WorkItemId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Guid>)g.Select(r => r.DisciplineId.Value).ToList());

        // The tags the same way: a third set-based query, and a card that can say what it is
        // filed under - which the index filters by and until now could not show.
        var tags = (await _db.Set<WorkItemTagRow>().AsNoTracking()
                .Where(r => ids.Contains(r.WorkItemId))
                .ToListAsync(ct))
            .GroupBy(r => r.WorkItemId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Guid>)g.Select(r => r.TagId.Value).ToList());

        // Technology names for the facts, one query for the page: the Code facet holds ids, and
        // a card that said "a1b2c3…" would be worse than one that said nothing.
        var technologyIds = rows
            .SelectMany(r => r.Facets.OfType<CodeFacet>().SelectMany(c => c.TechStack))
            .Distinct()
            .ToList();
        var technologyNames = technologyIds.Count == 0
            ? new Dictionary<TechnologyId, string>()
            : await _db.Technologies.AsNoTracking()
                .Where(t => technologyIds.Contains(t.Id))
                .Select(t => new { t.Id, t.Name })
                .ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        // The lead of every card - a film's clip and poster, else the cover - in one read for the
        // page. Full assets rather than the cover's narrow projection, because a clip needs its
        // duration and a hero its focal point.
        var leadIds = rows
            .SelectMany(r => LeadMedia.Candidates(r.Facets, r.CoverImage))
            .Distinct()
            .ToList();
        var leadAssets = leadIds.Count == 0
            ? new Dictionary<MediaId, Folio.Domain.Media.MediaAsset>()
            : (await _db.MediaAssets.AsNoTracking().Where(m => leadIds.Contains(m.Id)).ToListAsync(ct))
                .ToDictionary(m => m.Id);

        var mapped = rows
            .Select(r => new WorkItemListRow(
                r.Id.Value,
                facets.TryGetValue(r.Id, out var f) ? f : Array.Empty<FacetKind>(),
                disciplines.TryGetValue(r.Id, out var d) ? d : Array.Empty<Guid>(),
                r.Title, r.Summary, r.Slug.Value,
                r.CoverImage?.Value,
                r.Cover is { } c
                    ? new CoverImageRow(c.Id.Value, c.StorageKey, c.AltText, c.Width, c.Height, c.Placeholder,
                        Renditions(c.Rendition))
                    : null,
                r.State, r.PublishedAt, r.Period.Start, r.Period.End,
                r.PrimaryLanguage,
                tags.TryGetValue(r.Id, out var t) ? t : Array.Empty<Guid>(),
                WorkFacts.Describe(r.Facets, id => technologyNames.TryGetValue(id, out var n) ? n : null),
                r.ScheduledPublishAt,
                r.Translations,
                r.Seo,
                LeadMedia.Choose(r.Facets, r.CoverImage, leadAssets),
                r.UpdatedAt,
                r.ReadyAt,
                r.ReadyBy?.Value))
            .ToList();

        return new Page<WorkItemListRow>(mapped, total, page.Number, page.Size);
    }

    /// <summary>
    /// Tracked, unlike every other listing here, because its callers delete what it returns.
    ///
    /// <para>The concurrency stamp is a shadow property, and an untracked entity does not carry
    /// one - so removing a row loaded without tracking issues a DELETE whose WHERE clause matches
    /// nothing, and EF reports a concurrency conflict. It surfaced as a 500 on deleting a
    /// portfolio, which is the one delete that must not fail: the whole reason it is a hard delete
    /// is that a portfolio is personal data.</para>
    /// </summary>
    public async Task<IReadOnlyList<WorkItem>> ListAll(
        PortfolioId portfolioId, bool publishedOnly, CancellationToken ct) =>
        await Filtered(portfolioId, WorkFilter.All, publishedOnly)
            .AsTracking()
            // The same order the owner's list uses, for the same reason: a share link's preview
            // is built from this, and drafts with no publication date must not reshuffle.
            .OrderByDescending(w => w.PublishedAt)
            .ThenByDescending(w => EF.Property<DateTimeOffset>(w, TimestampInterceptor.CreatedAt))
            .ThenBy(w => w.Title)
            .ThenBy(w => w.Id)
            .ToListAsync(ct);

    /// <summary>
    /// Every dimension narrows in SQL, through the projection tables. This is the whole reason
    /// those tables exist: facets live in a JSON column, so "the work that has a game facet" is
    /// not a predicate any provider can index, and answering it in memory would mean reading
    /// every row of every portfolio to render one page of cards.
    /// </summary>
    /// <summary>
    /// One page of published work, continuing from a cursor rather than skipping a count.
    ///
    /// <para>Ordered by <c>(PublishedAt desc, Id desc)</c>, which is the index
    /// <c>IX_WorkItems_PortfolioId_State_PublishedAt</c> already covers. The id is in the sort
    /// because the timestamp is not unique - two items published in one import share it, and a
    /// tie on the sort key silently drops every row after the first.</para>
    ///
    /// <para>One row more than asked for is read, and then dropped. That is how the caller learns
    /// whether a next page exists without a second COUNT over the whole filtered set.</para>
    /// </summary>
    public async Task<(IReadOnlyList<WorkItem> Items, bool HasMore)> ListAfter(
        PortfolioId portfolioId, WorkFilter filter, WorkCursor? after, int size, CancellationToken ct)
    {
        var query = Filtered(portfolioId, filter, publishedOnly: true);

        // Compared and ordered on the same two columns, so the boundary and the sort agree. Both
        // are expressed without reaching inside a value object: EF maps `w.Slug` to its column,
        // and a member access on the converted value is what made the previous version
        // untranslatable.
        if (after is not null)
        {
            var parsed = Slug.Create(after.Slug);
            if (parsed.IsFailure) return (Array.Empty<WorkItem>(), false);

            var boundary = parsed.Value;

            query = query.Where(w =>
                w.PublishedAt < after.PublishedAt
                || (w.PublishedAt == after.PublishedAt && w.Slug < boundary));
        }

        var rows = await query
            .OrderByDescending(w => w.PublishedAt)
            .ThenByDescending(w => w.Slug)
            .Take(size + 1)
            .ToListAsync(ct);

        return rows.Count > size
            ? (rows.Take(size).ToList(), true)
            : (rows, false);
    }

    private IQueryable<WorkItem> Filtered(PortfolioId portfolioId, WorkFilter filter, bool publishedOnly)
    {
        var query = _db.WorkItems.AsNoTracking().Where(w => w.PortfolioId == portfolioId);

        if (publishedOnly) query = query.Where(w => w.State == PublicationState.Published);

        if (filter.Facets.Count > 0)
        {
            var kinds = filter.Facets.ToList();
            query = query.Where(w => _db.Set<WorkItemFacetRow>()
                .Any(r => r.WorkItemId == w.Id && kinds.Contains(r.Kind)));
        }

        if (filter.Disciplines.Count > 0)
        {
            var ids = filter.Disciplines.ToList();
            query = query.Where(w => _db.Set<WorkItemDisciplineRow>()
                .Any(r => r.WorkItemId == w.Id && ids.Contains(r.DisciplineId)));
        }

        if (filter.Tags.Count > 0)
        {
            var ids = filter.Tags.ToList();
            query = query.Where(w => _db.Set<WorkItemTagRow>()
                .Any(r => r.WorkItemId == w.Id && ids.Contains(r.TagId)));
        }

        return query;
    }

    /// <summary>
    /// ARCHITECTURE 02.3's candidate set, counted in SQL.
    ///
    /// <para>Four small queries rather than one join of everything: each projection is a separate
    /// index, and letting the database answer "which items share a tag with this one" four times
    /// is cheaper and far more readable than a single query that outer-joins five tables and then
    /// has to de-duplicate the row explosion.</para>
    ///
    /// <para>Threads are the exception - they have no projection table, so the evidence is read
    /// from the thread aggregates. There are a handful of threads per portfolio by construction:
    /// a throughline that had to be paged would not be a throughline.</para>
    /// </summary>
    public async Task<IReadOnlyList<RelatedCandidate>> FindRelated(
        PortfolioId portfolioId, WorkItemId sourceId, CancellationToken ct)
    {
        var sourceTechnologies = await _db.Set<WorkItemTechnologyRow>().AsNoTracking()
            .Where(r => r.WorkItemId == sourceId).Select(r => r.TechnologyId).ToListAsync(ct);

        var sourceTags = await _db.Set<WorkItemTagRow>().AsNoTracking()
            .Where(r => r.WorkItemId == sourceId).Select(r => r.TagId).ToListAsync(ct);

        var candidates = await _db.WorkItems.AsNoTracking()
            .Where(w => w.PortfolioId == portfolioId
                        && w.Id != sourceId
                        && w.State == PublicationState.Published)
            .Select(w => new
            {
                w.Id,
                w.Title,
                Slug = w.Slug.Value,
                w.Summary,
                w.PublishedAt,
                Translations = EF.Property<List<Translation>>(w, "_translations"),
                // The same correlated lookup the list uses, for the same reason: see ListByPortfolio.
                Cover = _db.MediaAssets
                    .Where(m => m.Id == w.CoverImage)
                    .Select(m => new
                    {
                        m.Id,
                        m.StorageKey,
                        m.AltText,
                        m.Width,
                        m.Height,
                        m.Placeholder,
                        // The renditions ride in the same column read, so a card can offer a
                        // srcset without a second request per cover.
                        Rendition = EF.Property<Folio.Domain.Media.MediaRendition>(m, "_rendition"),
                    })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        if (candidates.Count == 0) return Array.Empty<RelatedCandidate>();

        var ids = candidates.Select(c => c.Id).ToList();

        var sharedTechnologies = (await _db.Set<WorkItemTechnologyRow>().AsNoTracking()
                .Where(r => ids.Contains(r.WorkItemId) && sourceTechnologies.Contains(r.TechnologyId))
                .ToListAsync(ct))
            .GroupBy(r => r.WorkItemId)
            .ToDictionary(g => g.Key, g => g.Count());

        var sharedTags = (await _db.Set<WorkItemTagRow>().AsNoTracking()
                .Where(r => ids.Contains(r.WorkItemId) && sourceTags.Contains(r.TagId))
                .ToListAsync(ct))
            .GroupBy(r => r.WorkItemId)
            .ToDictionary(g => g.Key, g => g.Count());

        var disciplines = (await _db.Set<WorkItemDisciplineRow>().AsNoTracking()
                .Where(r => ids.Contains(r.WorkItemId))
                .ToListAsync(ct))
            .GroupBy(r => r.WorkItemId)
            .ToDictionary(g => g.Key, g => g.Select(r => r.DisciplineId).ToList());

        var threads = await _db.Threads.AsNoTracking()
            .Where(t => t.PortfolioId == portfolioId)
            .ToListAsync(ct);

        var sharedThreads = threads
            .Where(t => t.Evidence.Any(e => e.Work == sourceId))
            .SelectMany(t => t.Evidence.Select(e => e.Work))
            .Where(w => w != sourceId)
            .GroupBy(w => w)
            .ToDictionary(g => g.Key, g => g.Count());

        return candidates
            .Select(c => new RelatedCandidate(
                c.Id, c.Title, c.Slug, c.Summary,
                disciplines.TryGetValue(c.Id, out var d) ? d : new List<DisciplineId>(),
                sharedThreads.GetValueOrDefault(c.Id),
                sharedTechnologies.GetValueOrDefault(c.Id),
                sharedTags.GetValueOrDefault(c.Id),
                c.PublishedAt,
                c.Cover is { } cover
                    ? new CoverImageRow(cover.Id.Value, cover.StorageKey, cover.AltText, cover.Width, cover.Height, cover.Placeholder,
                        Renditions(cover.Rendition))
                    : null,
                c.Translations))
            .ToList();
    }

    private static IReadOnlyList<CoverVariantRow> Renditions(Folio.Domain.Media.MediaRendition? rendition) =>
        rendition?.Variants.Select(v => new CoverVariantRow(v.Format.ToString(), v.Width, v.StorageKey)).ToList()
        ?? (IReadOnlyList<CoverVariantRow>)Array.Empty<CoverVariantRow>();

    public void Add(WorkItem item) => _db.WorkItems.Add(item);
    public void Remove(WorkItem item) => _db.WorkItems.Remove(item);
}
