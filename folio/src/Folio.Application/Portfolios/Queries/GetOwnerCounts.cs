using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.Domain.Work;

namespace Folio.Application.Portfolios;

/// <summary>
/// The numbers beside the admin's sidebar entries, in one read: how many pieces, files and pages
/// there are, how much is waiting on the owner, and how many share links are live. The sidebar is
/// on every admin screen, so one small question here stands in for six list calls a navigation.
///
/// <para>Parked deliveries belong to the instance, not to the portfolio, and the list that shows
/// them is an administrator's. Anybody else gets null - no number for a screen they cannot open.</para>
/// </summary>
public sealed record GetOwnerCountsQuery(Guid ActorId, Guid PortfolioId) : IQuery<OwnerCountsDto>;

/// <summary>
/// <paramref name="Work"/> counts every piece outside the bin, whatever its state, and
/// <paramref name="Binned"/> the ones in it (they leave after thirty days);
/// <paramref name="InboxWaiting"/> is feedback still waiting for a decision;
/// <paramref name="ShareLinksActive"/> is links neither revoked nor expired;
/// <paramref name="DeliveriesParked"/> is messages that stopped after their last retry;
/// <paramref name="Users"/> is the accounts that can sign in here, deleted ones left out - the
/// number beside the Users tab, and like the parked deliveries an administrator's alone.
/// </summary>
public sealed record OwnerCountsDto(
    int Work, int Media, int Pages, int InboxWaiting, int ShareLinksActive, int? DeliveriesParked, int Binned = 0,
    int? Users = null);

public sealed class GetOwnerCountsHandler : IQueryHandler<GetOwnerCountsQuery, OwnerCountsDto>
{
    private static readonly PageRequest JustTheTotal = PageRequest.Of(1, 1);

    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IBinnedWorkItems _bin;
    private readonly IMediaAssetRepository _media;
    private readonly IPageRepository _pages;
    private readonly IFeedbackRepository _feedback;
    private readonly IShareLinkRepository _links;
    private readonly IUserRepository _users;
    private readonly IOutboxReader _outbox;
    private readonly IDateTimeProvider _clock;

    public GetOwnerCountsHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work, IBinnedWorkItems bin, IMediaAssetRepository media,
        IPageRepository pages, IFeedbackRepository feedback, IShareLinkRepository links,
        IUserRepository users, IOutboxReader outbox, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _work = work;
        _bin = bin;
        _media = media;
        _pages = pages;
        _feedback = feedback;
        _links = links;
        _users = users;
        _outbox = outbox;
        _clock = clock;
    }

    public async Task<Result<OwnerCountsDto>> Handle(GetOwnerCountsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<OwnerCountsDto>.Fail(portfolio.Error);
        var p = portfolio.Value;

        // One after another: the repositories share a unit of work, which takes one query at a time.
        var work = await _work.ListByPortfolio(p.Id, WorkFilter.All, publishedOnly: false, JustTheTotal, ct);
        // The bin is small by construction - a piece leaves it after thirty days - so its list is the count.
        var binned = await _bin.ListForPortfolio(p.Id, ct);
        var media = await _media.List(p.OwnerId, null, JustTheTotal, ct);
        var pages = await _pages.ListByPortfolio(p.Id, publishedOnly: false, ct);
        var waiting = await _feedback.CountPending(p.Id, ct);
        var links = await _links.ListByPortfolio(p.Id, ct);

        var actor = await _users.GetById(new UserId(q.ActorId), ct);
        var administrator = actor is { Status: UserStatus.Active, Role: UserRole.Administrator };
        int? parked = administrator ? (await _outbox.List(OutboxView.Parked, JustTheTotal, ct)).TotalCount : null;
        int? people = administrator ? (await _users.List(ct)).Count(u => u.Status != UserStatus.Deleted) : null;

        return Result<OwnerCountsDto>.Ok(new OwnerCountsDto(
            work.TotalCount,
            media.TotalCount,
            pages.Count,
            waiting,
            links.Count(l => !l.IsPreview && l.IsActive(_clock)),
            parked,
            binned.Count,
            people));
    }
}
