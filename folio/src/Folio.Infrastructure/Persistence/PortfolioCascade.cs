using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// The one list of everything a portfolio owns.
///
/// <para>Loaded and removed through the change tracker rather than deleted in bulk, deliberately.
/// A set-based delete would be faster and would skip the interceptors - which is the point: the
/// audit entries, the outbox rows and the media-reference projection all come from
/// <c>SaveChanges</c>, and a delete that bypassed them would leave the projection describing rows
/// that no longer exist.</para>
///
/// <para>Tracked, for the reason spelled out on <c>WorkItemRepository.ListAll</c>: the concurrency
/// stamp is a shadow property, an untracked entity does not carry one, and removing it issues a
/// DELETE that matches nothing.</para>
/// </summary>
public sealed class PortfolioCascade : IPortfolioCascade
{
    private readonly FolioDbContext _db;

    public PortfolioCascade(FolioDbContext db) => _db = db;

    public async Task Erase(PortfolioId portfolioId, CancellationToken ct)
    {
        await Remove<Domain.Work.WorkItem>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Feedbacks.Feedback>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Sharing.ShareLink>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Sharing.ShareLinkView>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Sharing.ShareLinkView>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Presentation.PresentationProfile>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Threads.Thread>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Pages.Page>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Site.Redirect>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Site.SpecPreset>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Site.SiteSettings>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Notifications.NotificationSettings>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Assistant.Conversation>(x => x.PortfolioId == portfolioId, ct);

        // SPEC 4: visits are the portfolio's, and nothing about them is worth keeping once the
        // portfolio is gone. The rollups go too - an aggregate of a deleted site is still a
        // record of its traffic.
        await Remove<Domain.Visits.VisitSession>(x => x.PortfolioId == portfolioId, ct);
        await Remove<Domain.Visits.VisitDailyRollup>(x => x.PortfolioId == portfolioId, ct);
    }

    private async Task Remove<T>(
        System.Linq.Expressions.Expression<Func<T, bool>> scoped, CancellationToken ct)
        where T : class
    {
        var rows = await _db.Set<T>().Where(scoped).ToListAsync(ct);
        if (rows.Count > 0) _db.Set<T>().RemoveRange(rows);
    }
}
