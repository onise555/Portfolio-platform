using Folio.Application.Abstractions;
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

    public async Task<IReadOnlyList<Application.Contracts.SystemRedirectDto>> List(
        string portfolioSlug, CancellationToken ct)
    {
        // The portfolio's own moves first: they also name the scopes its pieces' redirects were
        // written under before the move, which still resolve and so still belong in the list.
        var own = await _db.Set<SlugRedirect>().AsNoTracking()
            .Where(r => r.Kind == "Portfolio" && r.NewSlug == portfolioSlug)
            .ToListAsync(ct);

        var scopes = own.Select(r => r.OldSlug).Append(portfolioSlug).Distinct().ToList();

        var pieces = await _db.Set<SlugRedirect>().AsNoTracking()
            .Where(r => r.Kind == "WorkItem" && scopes.Contains(r.Scope))
            .ToListAsync(ct);

        return own
            .Select(r => new Application.Contracts.SystemRedirectDto("Portfolio", r.OldSlug, r.NewSlug, r.CreatedAt))
            .Concat(pieces.Select(r => new Application.Contracts.SystemRedirectDto(
                "WorkItem", Application.Common.PublicPaths.Work(r.OldSlug),
                Application.Common.PublicPaths.Work(r.NewSlug), r.CreatedAt)))
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.FromPath, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<string?> ResolveWorkItem(string portfolioSlug, string oldSlug, CancellationToken ct) =>
        await _db.Set<SlugRedirect>()
            .Where(r => r.Kind == "WorkItem" && r.Scope == portfolioSlug && r.OldSlug == oldSlug)
            .Select(r => r.NewSlug)
            .FirstOrDefaultAsync(ct);
}
