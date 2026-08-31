using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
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
/// twenty-five, and the failure when one is missed is silent: the delete succeeds, the 409 never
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
        "SystemNote.Clip",
        "GalleryItem.Media",
        "Panel.Image",
        "Panel.DeliveredShot",
        "GenerationStep.References",
        "GenerationStep.Output",
        "Profile.Avatar",
        "CertificateEntry.Image",

        // Technology
        "CodeFacet.TechStack",
        "SkillEmphasis.Technology",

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
        "ThreadEvidence.Discipline"
    };

    private readonly FolioDbContext _db;

    public ReferenceGuard(FolioDbContext db) => _db = db;

    public async Task<int> CountUsages(ReferencedResource resource, Guid id, CancellationToken ct)
    {
        var work = await _db.WorkItems.AsNoTracking().ToListAsync(ct);
        var portfolios = await _db.Portfolios.AsNoTracking().ToListAsync(ct);

        // Threads are read for the discipline count alone. A thread that lost a discipline can
        // fall below the two it needs to be a throughline at all, which is why deleting one is
        // refused rather than left to repair itself.
        var threads = resource == ReferencedResource.Discipline
            ? await _db.Threads.AsNoTracking().ToListAsync(ct)
            : new List<Domain.Threads.Thread>();

        return resource switch
        {
            ReferencedResource.Media => CountMedia(work, portfolios, new MediaId(id)),
            ReferencedResource.Technology => CountTechnology(work, portfolios, new TechnologyId(id)),
            ReferencedResource.Tool => CountTool(work, new ToolId(id)),
            ReferencedResource.Discipline => CountDiscipline(work, portfolios, threads, new DisciplineId(id)),
            ReferencedResource.Tag => CountTag(work, portfolios, new TagId(id)),
            _ => 0
        };
    }

    private static int CountMedia(
        IReadOnlyList<WorkItem> work, IReadOnlyList<Portfolio> portfolios, MediaId id)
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
            count += game.Systems.Count(s => s.Clip == id);

        if (item.Facet<GalleryFacet>() is { } gallery)
            count += gallery.Items.Count(i => i.Media == id);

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
        + portfolios.Sum(p => p.Skills.Count(s => s.Technology == id));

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
        IReadOnlyList<Domain.Threads.Thread> threads, DisciplineId id) =>
        work.Count(w => w.Disciplines.Contains(id))
        + work.Count(w => w.Facet<DesignFacet>()?.Discipline == id)
        + portfolios.Sum(p => p.Sections.Count(s => s.Filter.Disciplines.Contains(id)))
        + portfolios.Sum(p => p.Skills.Count(s => s.Disciplines.Contains(id)))
        + threads.Sum(t => t.Evidence.Count(e => e.Discipline == id));
}
