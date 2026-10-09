using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Persistence.Projections;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Counts references in memory rather than in SQL, because almost every reference lives inside a
/// JSON column (facets, blocks, galleries, skills) which no provider can index into.
///
/// <para>That is affordable here and only here: a portfolio has tens of work items, not millions.
/// The projection tables added alongside this could answer some of these questions in SQL, but
/// deliberately do not answer this one — they cover the references a page filters on, not every
/// place an id can hide, and a guard that checked only the indexed half would be worse than one
/// that checks all of it slowly.</para>
///
/// <para><see cref="CoveredSites"/> lists every place a reference can live, written down so a test
/// can compare it against what the domain actually contains. Facets took this from three sites to
/// twenty-eight, and the failure when one is missed is silent: the delete succeeds, the 409 never
/// fires, and a panel renders a blank frame months later, far from the cause. That list is the
/// only reason it cannot happen quietly.</para>
/// </summary>
public sealed class ReferenceGuard : IReferenceGuard
{
    /// <summary>
    /// Every declared reference site, as <c>Type.Property</c>. Compared against the domain by
    /// <c>ReferenceRules</c> in the guardrail suite: adding a field that holds a media, technology,
    /// tool, tag or discipline id fails that test until it is counted here.
    /// </summary>
    public static readonly IReadOnlySet<string> CoveredSites = new HashSet<string>
    {
        // Media
        "WorkItem.CoverImage",
        "MediaBlock.Media",
        "ComparisonBlock.Before",
        "ComparisonBlock.After",
        "FilmFacet.Video",
        "FilmFacet.Poster",
        "GameFacet.Trailer",
        "SystemNote.Clip",
        "GalleryItem.Media",
        "BoardItem.Media",
        "Panel.Image",
        "Panel.DeliveredShot",
        "GenerationStep.References",
        "GenerationStep.Output",
        "Profile.Avatar",
        "CertificateEntry.Image",
        "ExperienceEntry.Logo",
        "EducationEntry.Logo",
        "MediaCollectionItem.Media",
        "SeoMetadata.OgImage",
        "SiteSettings.DefaultOgImage",
        "SiteSettings.Favicon",
        "User.Avatar",
        "Technology.Mark",
        "Tool.Mark",
        "MediaAsset.Poster",

        // Technology
        "CodeFacet.TechStack",
        "SkillEmphasis.Technology",
        "ExperienceEntry.Technologies",

        // Tool
        "FilmFacet.Tools",
        "DesignFacet.Tools",

        // Tag
        "WorkItem.Tags",
        "WorkFilter.Tags",

        // Discipline
        "WorkItem.Disciplines",
        "DesignFacet.Discipline",
        "WorkFilter.Disciplines",
        "SkillEmphasis.Disciplines",
        "ExperienceEntry.Disciplines",
        "EducationEntry.Disciplines",
        "CertificateEntry.Disciplines",
        "Profession.Disciplines",
        "ThreadEvidence.Discipline",
        "ShareLink.Focus",

        // Work item. WorkItemId was not in the walked set at all, so none of these was ever
        // looked for - and five of the eight were also never cleaned when the item was deleted.
        // Three of them live inside JSON columns, where a foreign key sees one opaque string.
        "Portfolio.Showcase",
        "SkillEmphasis.Evidence",
        "CvLensSettings.Projects",
        "ShareLink.Highlighted",
        "ShareLink.ScopedTo",
        "ContentSnapshot.WorkItem",
        "MediaCollection.WorkItem",
        "FeedbackTarget.WorkItemId",
        "ThreadEvidence.Work"
    };

    private readonly FolioDbContext _db;

    public ReferenceGuard(FolioDbContext db) => _db = db;

    /// <summary>
    /// Counted in SQL against the projection tables.
    ///
    /// <para>This used to load every work item, portfolio, collection and settings row into
    /// memory with all of their JSON, on every delete - and its own comment said the fix was a
    /// join table. The five work-item projections already existed; <c>MediaReferences</c> was
    /// added for the one resource whose references live in five different aggregates.</para>
    ///
    /// <para>Portfolio-level references stay in memory deliberately: section filters and skill
    /// emphases are a handful of rows inside one portfolio's JSON, there is one portfolio per
    /// deployment, and a projection for them would be maintenance for no measurable gain. The
    /// query-count guardrail is what keeps that judgement honest.</para>
    /// </summary>
    /// <summary>One grouped read of the projection for a whole library page, rather than a COUNT per card.</summary>
    public async Task<IReadOnlyDictionary<Guid, int>> CountMediaUsages(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new Dictionary<Guid, int>();

        var wanted = ids.Select(id => new MediaId(id)).ToList();
        var rows = await _db.MediaReferences.AsNoTracking()
            .Where(r => wanted.Contains(r.MediaId))
            .Select(r => new { r.MediaId, r.Occurrences })
            .ToListAsync(ct);

        var counts = ids.ToDictionary(id => id, _ => 0);
        foreach (var row in rows) counts[row.MediaId.Value] += row.Occurrences;
        return counts;
    }

    public async Task<int> CountUsages(ReferencedResource resource, Guid id, CancellationToken ct)
    {
        // One portfolio per deployment. Read for the section filters and skills that live in its
        // JSON and have no projection - a bounded, single-row cost.
        // Loaded only where its JSON actually holds a reference. Media lives in the projection
        // now, and a tool is never named in a section filter or a skill - reading the row for
        // those was work with no answer in it.
        var needsPortfolio = resource is ReferencedResource.Technology
            or ReferencedResource.Tag or ReferencedResource.Discipline
            or ReferencedResource.WorkItem;

        var portfolios = needsPortfolio
            ? await _db.Portfolios.AsNoTracking().ToListAsync(ct)
            : new List<Portfolio>();

        // Thread evidence is a JSON column, so this one genuinely cannot be a COUNT. It is
        // bounded by construction rather than by luck: a throughline is a named argument a person
        // wrote, and a portfolio has a handful. If that ever stops being true the answer is a
        // ThreadEvidence projection, not a cleverer query - and the query-count guardrail is
        // what would notice.
        var threads = resource is ReferencedResource.Discipline or ReferencedResource.WorkItem
            ? await _db.Threads.AsNoTracking().ToListAsync(ct)
            : new List<Domain.Threads.Thread>();

        // A share link's highlights and a feedback's target are JSON, so neither can be a COUNT.
        // Loaded only for the one resource that needs them, and bounded the same way the portfolio
        // read is: one owner's own links and one owner's own feedback. If either stops being a
        // handful the answer is a projection table, and the query-count budget below is what
        // would say so.
        var links = resource == ReferencedResource.WorkItem
            ? await _db.ShareLinks.AsNoTracking().ToListAsync(ct)
            : new List<Domain.Sharing.ShareLink>();

        var feedbacks = resource == ReferencedResource.WorkItem
            ? await _db.Feedbacks.AsNoTracking().ToListAsync(ct)
            : new List<Domain.Feedbacks.Feedback>();

        return resource switch
        {
            ReferencedResource.Media =>
                await _db.MediaReferences.AsNoTracking()
                    .Where(r => r.MediaId == new MediaId(id))
                    .SumAsync(r => r.Occurrences, ct),

            ReferencedResource.Technology =>
                await _db.Set<WorkItemTechnologyRow>().AsNoTracking()
                    .CountAsync(r => r.TechnologyId == new TechnologyId(id), ct)
                + portfolios.Sum(p => p.Skills.Count(sk => sk.Technology == new TechnologyId(id)))
                // A job's tools, on the portfolio rows already loaded: deleting a technology a job
                // names would leave a tag that names nothing.
                + portfolios.Sum(p => p.Experience.Count(e => e.Technologies.Contains(new TechnologyId(id)))),

            ReferencedResource.Tool =>
                await _db.Set<WorkItemToolRow>().AsNoTracking()
                    .CountAsync(r => r.ToolId == new ToolId(id), ct),

            ReferencedResource.Tag =>
                await _db.Set<WorkItemTagRow>().AsNoTracking()
                    .CountAsync(r => r.TagId == new TagId(id), ct)
                + portfolios.Sum(p => p.Sections.Count(sec => sec.Filter.Tags.Contains(new TagId(id)))),

            ReferencedResource.Discipline =>
                await _db.Set<WorkItemDisciplineRow>().AsNoTracking()
                    .CountAsync(r => r.DisciplineId == new DisciplineId(id), ct)
                + threads.Sum(t => t.Evidence.Count(e => e.Discipline == new DisciplineId(id)))
                + await _db.ShareLinks.AsNoTracking()
                    .CountAsync(l => l.Focus == new DisciplineId(id), ct)
                + portfolios.Sum(p => p.Sections.Count(sec => sec.Filter.Disciplines.Contains(new DisciplineId(id))))
                + portfolios.Sum(p => p.Skills.Count(sk => sk.Disciplines.Contains(new DisciplineId(id))))
                // The history, on the same portfolio rows already loaded above - so naming a
                // practice on a job or a degree costs no extra query, and deleting that practice
                // is refused for the same reason it is refused when a skill names it.
                + portfolios.Sum(p => p.Experience.Count(e => e.Disciplines.Contains(new DisciplineId(id))))
                + portfolios.Sum(p => p.Education.Count(e => e.Disciplines.Contains(new DisciplineId(id))))
                + portfolios.Sum(p => p.Certificates.Count(c => c.Disciplines.Contains(new DisciplineId(id))))
                + portfolios.Sum(p => p.Professions.Count(pr => pr.Disciplines.Contains(new DisciplineId(id)))),

            // Nine sites, three of them SQL columns and six inside JSON. The JSON ones are read
            // per portfolio rather than per row: a share link's highlights, a skill's evidence, a
            // feedback target and a thread's citations are all bounded by one owner's own work.
            ReferencedResource.WorkItem =>
                await _db.ContentSnapshots.AsNoTracking()
                    .CountAsync(sn => sn.WorkItem == new WorkItemId(id), ct)
                + await _db.MediaCollections.AsNoTracking()
                    .CountAsync(c => c.WorkItem == new WorkItemId(id), ct)
                + links.Count(l => l.ScopedTo == new WorkItemId(id))
                + links.Sum(l => l.Highlighted.Count(w => w == new WorkItemId(id)))
                + feedbacks.Count(f => f.Target.WorkItemId == new WorkItemId(id))
                + threads.Sum(t => t.Evidence.Count(e => e.Work == new WorkItemId(id)))
                + portfolios.Sum(p => p.Showcase.Count(w => w == new WorkItemId(id)))
                + portfolios.Sum(p => p.Skills.Sum(sk => sk.Evidence.Count(e => e == new WorkItemId(id))))
                // The pieces put forward on a CV, per lens: a CV that named a deleted piece would
                // print a blank where the reader was promised a project.
                + portfolios.Sum(p => p.CvSettings.Shaped.Values.Sum(s => s.Projects.Count(w => w == new WorkItemId(id)))),

            _ => 0,
        };
    }

    private static int CountMedia(
        IReadOnlyList<WorkItem> work, IReadOnlyList<Portfolio> portfolios,
        IReadOnlyList<Domain.Media.MediaCollection> collections,
        IReadOnlyList<Domain.Site.SiteSettings> settings,
        IReadOnlyList<Domain.Users.User> users,
        MediaId id)
    {
        var count = work.Count(w => w.CoverImage == id);

        count += work.Sum(w => w.Blocks.Count(b => b switch
        {
            MediaBlock m => m.Media == id,
            ComparisonBlock c => c.Before == id || c.After == id,
            _ => false
        }));

        // Counted per occurrence rather than per item: the number is shown to the owner as
        // "still used in N places", and two panels using one frame is two places to go and fix.
        count += work.Sum(w => MediaInFacets(w, id));

        count += portfolios.Count(p => p.Profile.Avatar == id);
        count += portfolios.Sum(p => p.Certificates.Count(c => c.Image == id));
        count += portfolios.Sum(p => p.Experience.Count(e => e.Logo == id));
        count += portfolios.Sum(p => p.Education.Count(e => e.Logo == id));

        count += collections.Sum(c => c.Items.Count(i => i.Media == id));
        count += settings.Count(x => x.DefaultOgImage == id);
        count += settings.Count(x => x.Favicon == id);
        count += users.Count(u => u.Avatar == id);

        return count;
    }

    private static int MediaInFacets(WorkItem item, MediaId id)
    {
        var count = 0;

        if (item.Facet<FilmFacet>() is { } film)
        {
            if (film.Video == id) count++;
            if (film.Poster == id) count++;
        }

        if (item.Facet<GameFacet>() is { } game)
        {
            if (game.Trailer == id) count++;
            count += game.Systems.Count(s => s.Clip == id);
        }

        if (item.Facet<GalleryFacet>() is { } gallery)
            count += gallery.Items.Count(i => i.Media == id);

        if (item.Facet<BoardsFacet>() is { } boards)
            count += boards.Boards.Sum(b => b.Items.Count(i => i.Media == id));

        if (item.Facet<SequenceFacet>() is { } sequence)
        {
            count += sequence.Panels.Count(p => p.Image == id);
            count += sequence.Panels.Count(p => p.DeliveredShot == id);
        }

        if (item.Facet<ProvenanceFacet>() is { } provenance)
        {
            count += provenance.Steps.Sum(s => s.References.Count(r => r == id));
            count += provenance.Steps.Count(s => s.Output == id);
        }

        return count;
    }

    private static int CountTechnology(
        IReadOnlyList<WorkItem> work, IReadOnlyList<Portfolio> portfolios, TechnologyId id) =>
        work.Count(w => w.Facet<CodeFacet>()?.TechStack.Contains(id) == true)
        + portfolios.Sum(p => p.Skills.Count(s => s.Technology == id))
        + portfolios.Sum(p => p.Experience.Count(e => e.Technologies.Contains(id)));

    private static int CountTool(IReadOnlyList<WorkItem> work, ToolId id) =>
        work.Count(w => w.Facet<FilmFacet>()?.Tools.Contains(id) == true)
        + work.Count(w => w.Facet<DesignFacet>()?.Tools.Contains(id) == true);

    private static int CountTag(
        IReadOnlyList<WorkItem> work, IReadOnlyList<Portfolio> portfolios, TagId id) =>
        work.Count(w => w.Tags.Contains(id))
        + portfolios.Sum(p => p.Sections.Count(s => s.Filter.Tags.Contains(id)));

    /// <summary>
    /// A section's filter counts as a reference, and it is the one this guard nearly missed. A
    /// section that filters on a deleted discipline does not error: it renders empty, on the
    /// front page, for as long as nobody notices. That is worse than a broken link.
    /// </summary>
    private static int CountDiscipline(
        IReadOnlyList<WorkItem> work, IReadOnlyList<Portfolio> portfolios,
        IReadOnlyList<Domain.Threads.Thread> threads, IReadOnlyList<Domain.Sharing.ShareLink> links, DisciplineId id) =>
        work.Count(w => w.Disciplines.Contains(id))
        + work.Count(w => w.Facet<DesignFacet>()?.Discipline == id)
        + portfolios.Sum(p => p.Sections.Count(s => s.Filter.Disciplines.Contains(id)))
        + portfolios.Sum(p => p.Skills.Count(s => s.Disciplines.Contains(id)))
        + threads.Sum(t => t.Evidence.Count(e => e.Discipline == id))
        + links.Count(l => l.Focus == id);
}
