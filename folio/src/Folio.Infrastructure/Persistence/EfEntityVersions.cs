using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Reads the shadow concurrency stamp EF already maintains, and formats it as an ETag.
///
/// <para>The stamp is the right source precisely because it is the one EF checks on write: an
/// ETag derived from anything else could match while the row had moved, which is worse than no
/// ETag at all - it would promise a guarantee it does not have.</para>
/// </summary>
public sealed class EfEntityVersions : IEntityVersions
{
    private readonly FolioDbContext _db;

    public EfEntityVersions(FolioDbContext db) => _db = db;

    public async Task<string?> Current(EntityKind kind, Guid id, CancellationToken ct)
    {
        // Projected to the stamp alone. Loading the aggregate to read one shadow column would
        // rehydrate every JSON payload it owns, on a check that runs before every write.
        var stamp = kind switch
        {
            EntityKind.WorkItem => await Stamp(_db.WorkItems.Where(x => x.Id == new WorkItemId(id)), ct),
            EntityKind.Portfolio => await Stamp(_db.Portfolios.Where(x => x.Id == new PortfolioId(id)), ct),
            EntityKind.Page => await Stamp(_db.Pages.Where(x => x.Id == new PageId(id)), ct),
            EntityKind.PresentationProfile =>
                await Stamp(_db.PresentationProfiles.Where(x => x.Id == new PresentationProfileId(id)), ct),
            _ => null,
        };

        // Quoted, because that is what an ETag is. An unquoted value is not a valid one and some
        // proxies will drop it.
        return stamp is { } value ? $"\"{value:N}\"" : null;
    }

    private static async Task<Guid?> Stamp<T>(IQueryable<T> query, CancellationToken ct) where T : class
    {
        var found = await query.AsNoTracking()
            .Select(x => (Guid?)EF.Property<Guid>(x, ConcurrencyStampInterceptor.PropertyName))
            .FirstOrDefaultAsync(ct);

        return found;
    }
}
