using Folio.Application.Abstractions;
using Folio.Domain.Work;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Four projected reads, one per table: the portfolio, its work, its pages and its throughlines.
/// ARCHITECTURE 06 budgets a public page two; the sitemap is allowed four because it is the one
/// route whose job is to list every kind of page there is, and each kind is its own table.
///
/// <para><c>UpdatedAtUtc</c> is a shadow column added centrally by the timestamp interceptor, so
/// it is reachable only through <c>EF.Property</c> - which is exactly why it used to be fetched
/// by a second pass over each table instead of being selected alongside everything else.</para>
/// </summary>
public sealed class SiteMapSource : ISiteMapSource
{
    private readonly FolioDbContext _db;

    public SiteMapSource(FolioDbContext db) => _db = db;

    public async Task<SiteMapPage?> ForSlug(string portfolioSlug, CancellationToken ct)
    {
        // Compared as a Slug rather than as its string: the column goes through a value converter,
        // so a provider can match the whole value and cannot see inside it to match .Value.
        var parsed = Domain.Common.Slug.Create(portfolioSlug);
        if (parsed.IsFailure) return null;

        var portfolio = await _db.Portfolios.AsNoTracking()
            .Where(p => p.Slug == parsed.Value && p.State == PublicationState.Published)
            .Select(p => new
            {
                p.Id,
                p.Slug,
                p.PublishedAt,
                UpdatedAt = EF.Property<DateTimeOffset>(p, TimestampInterceptor.UpdatedAt),
            })
            .FirstOrDefaultAsync(ct);

        if (portfolio is null) return null;

        var items = await _db.WorkItems.AsNoTracking()
            .Where(w => w.PortfolioId == portfolio.Id && w.State == PublicationState.Published)
            .Select(w => new
            {
                w.Slug,
                w.PublishedAt,
                w.PrimaryLanguage,
                UpdatedAt = EF.Property<DateTimeOffset>(w, TimestampInterceptor.UpdatedAt),
                Translations = EF.Property<List<Translation>>(w, "_translations"),
            })
            .ToListAsync(ct);

        var pages = await _db.Pages.AsNoTracking()
            .Where(p => p.PortfolioId == portfolio.Id && p.State == PublicationState.Published)
            .Select(p => new { p.Slug, UpdatedAt = EF.Property<DateTimeOffset>(p, TimestampInterceptor.UpdatedAt) })
            .ToListAsync(ct);

        // A throughline has no draft state: it is public from the moment it exists.
        var threads = await _db.Threads.AsNoTracking()
            .Where(t => t.PortfolioId == portfolio.Id)
            .Select(t => new { t.Slug, UpdatedAt = EF.Property<DateTimeOffset>(t, TimestampInterceptor.UpdatedAt) })
            .ToListAsync(ct);

        return new SiteMapPage(
            portfolio.Slug.Value,
            portfolio.PublishedAt,
            portfolio.UpdatedAt,
            items
                .Select(w => new SiteMapItem(
                    w.Slug.Value,
                    w.PublishedAt,
                    w.UpdatedAt,
                    w.PrimaryLanguage,
                    (w.Translations ?? new List<Translation>()).Select(t => t.Language).ToList()))
                .ToList(),
            pages.Select(p => new SiteMapLink(p.Slug.Value, p.UpdatedAt)).ToList(),
            threads.Select(t => new SiteMapLink(t.Slug.Value, t.UpdatedAt)).ToList());
    }
}
