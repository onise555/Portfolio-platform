using Folio.Application.Abstractions;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Seo;

/// <summary>
/// Proof that the outbox is load-bearing rather than decorative: these are the first real
/// subscribers. Both rewrite existing rows that pointed at the old slug, so a chain of
/// renames still resolves in a single hop.
/// </summary>

public sealed class SlugRedirectStore : ISlugRedirectStore
{
    private readonly FolioDbContext _db;

    public SlugRedirectStore(FolioDbContext db) => _db = db;

    public async Task<string?> ResolvePortfolio(string oldSlug, CancellationToken ct) =>
        await _db.Set<SlugRedirect>()
            .Where(r => r.Kind == "Portfolio" && r.OldSlug == oldSlug)
            .Select(r => r.NewSlug)
            .FirstOrDefaultAsync(ct);

    public async Task<string?> ResolveWorkItem(string portfolioSlug, string oldSlug, CancellationToken ct) =>
        await _db.Set<SlugRedirect>()
            .Where(r => r.Kind == "WorkItem" && r.Scope == portfolioSlug && r.OldSlug == oldSlug)
            .Select(r => r.NewSlug)
            .FirstOrDefaultAsync(ct);
}
