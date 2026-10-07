using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Repoints every holder of a taxonomy entry, tracked, for the use case to save in one go.
///
/// <para>Every piece is read, the bin included: a piece in the bin still names the entry, and
/// restoring it after the source was deleted would bring back an id that points at nothing. The
/// projection tables follow on save, because the projection interceptor reconciles them from the
/// pieces' new state - so the reference guard counts zero for the source the moment this commits.</para>
/// </summary>
public sealed class TaxonomyMerger : ITaxonomyMerger
{
    private readonly FolioDbContext _db;
    private readonly IDateTimeProvider _clock;

    public TaxonomyMerger(FolioDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<Result<int>> Repoint(ReferencedResource resource, Guid from, Guid into, CancellationToken ct)
    {
        var touched = 0;

        var work = await _db.WorkItems.IgnoreQueryFilters().ToListAsync(ct);

        foreach (var item in work)
        {
            var changed = resource switch
            {
                ReferencedResource.Technology => item.RepointTechnology(new TechnologyId(from), new TechnologyId(into)),
                ReferencedResource.Tool => item.RepointTool(new ToolId(from), new ToolId(into)),
                ReferencedResource.Tag => item.RepointTag(new TagId(from), new TagId(into)),
                ReferencedResource.Discipline => item.RepointDiscipline(new DisciplineId(from), new DisciplineId(into)),
                _ => false,
            };

            if (changed) touched++;
        }

        // Tools are named only by facets; the rest also live in the portfolio's own lists.
        if (resource is ReferencedResource.Technology or ReferencedResource.Tag or ReferencedResource.Discipline)
        {
            foreach (var portfolio in await _db.Portfolios.ToListAsync(ct))
            {
                var changed = resource switch
                {
                    ReferencedResource.Technology =>
                        portfolio.RepointTechnology(new TechnologyId(from), new TechnologyId(into), _clock),
                    ReferencedResource.Tag => portfolio.RepointTag(new TagId(from), new TagId(into), _clock),
                    _ => portfolio.RepointDiscipline(new DisciplineId(from), new DisciplineId(into), _clock),
                };

                if (changed.IsFailure) return Result<int>.Fail(changed.Error);
                if (changed.Value) touched++;
            }
        }

        if (resource == ReferencedResource.Discipline)
        {
            foreach (var thread in await _db.Threads.ToListAsync(ct))
            {
                var changed = thread.RepointDiscipline(new DisciplineId(from), new DisciplineId(into));
                if (changed.IsFailure) return Result<int>.Fail(changed.Error);
                if (changed.Value) touched++;
            }
        }

        if (resource is ReferencedResource.Tag or ReferencedResource.Discipline)
        {
            foreach (var link in await _db.ShareLinks.ToListAsync(ct))
            {
                var changed = resource == ReferencedResource.Tag
                    ? link.RepointTag(new TagId(from), new TagId(into))
                    : link.RepointDiscipline(new DisciplineId(from), new DisciplineId(into));
                if (changed) touched++;
            }
        }

        return Result<int>.Ok(touched);
    }
}
