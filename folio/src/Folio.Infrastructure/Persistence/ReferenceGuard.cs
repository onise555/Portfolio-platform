using Folio.Application.Abstractions;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Counts references in memory rather than in SQL, because almost every reference lives inside a
/// JSON column (tech stacks, tool lists, galleries, skills) which no provider can index into.
///
/// <para>That is affordable here and only here: a portfolio has tens of work items, not millions.
/// If this ever stops being true, the fix is a join table for the two many-to-many relationships,
/// not a cleverer query.</para>
/// </summary>
public sealed class ReferenceGuard : IReferenceGuard
{
    private readonly FolioDbContext _db;

    public ReferenceGuard(FolioDbContext db) => _db = db;

    public async Task<int> CountUsages(ReferencedResource resource, Guid id, CancellationToken ct)
    {
        var work = await _db.WorkItems.AsNoTracking().ToListAsync(ct);
        var portfolios = await _db.Portfolios.AsNoTracking().ToListAsync(ct);

        return resource switch
        {
            ReferencedResource.Media => CountMedia(work, portfolios, new Domain.Common.MediaId(id)),
            ReferencedResource.Technology => CountTechnology(work, portfolios, new Domain.Common.TechnologyId(id)),
            ReferencedResource.Tool => CountTool(work, new Domain.Common.ToolId(id)),
            ReferencedResource.Tag => work.Count(w => w.Tags.Contains(new Domain.Common.TagId(id))),
            _ => 0
        };
    }

    private static int CountMedia(
        IReadOnlyList<WorkItem> work, IReadOnlyList<Portfolio> portfolios, Domain.Common.MediaId id)
    {
        var count = work.Count(w => w.CoverImage == id);
        count += work.OfType<MediaProduction>().Count(m => m.Video == id);
        count += work.OfType<DesignWork>().Count(d => d.Gallery.Contains(id));
        count += work.Sum(w => w.Blocks.Count(b => b switch
        {
            MediaBlock m => m.Media == id,
            ComparisonBlock c => c.Before == id || c.After == id,
            _ => false
        }));
        count += portfolios.Count(p => p.Profile.Avatar == id);
        count += portfolios.Sum(p => p.Certificates.Count(c => c.Image == id));
        return count;
    }

    private static int CountTechnology(
        IReadOnlyList<WorkItem> work, IReadOnlyList<Portfolio> portfolios, Domain.Common.TechnologyId id) =>
        work.OfType<SoftwareProject>().Count(s => s.TechStack.Contains(id))
        + portfolios.Sum(p => p.Skills.Count(s => s.Technology == id));

    private static int CountTool(IReadOnlyList<WorkItem> work, Domain.Common.ToolId id) =>
        work.OfType<MediaProduction>().Count(m => m.Tools.Contains(id))
        + work.OfType<DesignWork>().Count(d => d.Tools.Contains(id));
}
