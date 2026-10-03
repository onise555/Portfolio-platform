using Folio.Application.Abstractions;
using Folio.Application.Notifications;
using Folio.Application.Audit;
using Folio.Application.Common;
using Folio.Application.Content;
using Folio.Application.Contracts;
using Folio.Application.Feedbacks;
using Folio.Application.Media;
using Folio.Application.Presentation;
using Folio.Application.Seo;
using Folio.Application.Sharing;
using Folio.Application.Site;
using Folio.Application.Threads;
using Folio.Application.Work;
using Folio.Domain.Common;

namespace Folio.Application.Portfolios;

/// <summary>
/// Everything the platform holds for one portfolio, as one document: the owner's data, in the
/// owner's hands, in the shapes the API already speaks. BUILD-PLAN U10 and SPEC §7.4 ask for
/// portability; the feedback author's export covered one person, this covers the owner.
///
/// <para>Composed from the same read models the owner's screens use rather than from the
/// tables, so a field the API would withhold is withheld here too, and a field it renames is
/// renamed here. Paged sources are drained page by page; a portfolio that outgrows the caps is
/// a different product.</para>
/// </summary>
public sealed record ExportPortfolioQuery(Guid ActorId, Guid PortfolioId) : IQuery<PortfolioExportDto>;

public sealed record ShareLinkExportDto(ShareLinkDto Link, IReadOnlyList<ShareLinkViewDto> Views);

public sealed record PortfolioExportDto(
    DateTimeOffset ExportedAt,
    PortfolioAdminDto Portfolio,
    IReadOnlyList<WorkItemDto> Work,
    IReadOnlyList<WorkItemSummaryDto> Bin,
    IReadOnlyList<MediaAssetDto> Media,
    IReadOnlyList<FeedbackAdminDto> Feedback,
    IReadOnlyList<ShareLinkExportDto> ShareLinks,
    IReadOnlyList<ThreadDto> Threads,
    IReadOnlyList<PageDto> Pages,
    IReadOnlyList<RedirectDto> Redirects,
    IReadOnlyList<SpecPresetDto> Presets,
    IReadOnlyList<ThemeDto> Themes,
    NotificationSettingsDto? Notifications,
    SiteSettingsDto? Site,
    IReadOnlyList<ContentSnapshotDto> Revisions,
    IReadOnlyList<AuditEntryDto> Audit);

public sealed class ExportPortfolioHandler : IQueryHandler<ExportPortfolioQuery, PortfolioExportDto>
{
    private const int PageSize = 200;
    private const int MaxPages = 50;

    private readonly IPortfolioRepository _portfolios;
    private readonly ITechnologyRepository _technologies;
    private readonly IWorkItemRepository _work;
    private readonly IPageRepository _pages;
    private readonly IThreadRepository _threads;
    private readonly IDateTimeProvider _clock;
    private readonly IQueryHandler<ListBinnedWorkQuery, IReadOnlyList<WorkItemSummaryDto>> _bin;
    private readonly IQueryHandler<ListMediaAssetsQuery, Page<MediaAssetDto>> _media;
    private readonly IQueryHandler<ListFeedbackQuery, Page<FeedbackAdminDto>> _feedback;
    private readonly IQueryHandler<ListShareLinksQuery, IReadOnlyList<ShareLinkDto>> _links;
    private readonly IQueryHandler<ListShareLinkViewsQuery, IReadOnlyList<ShareLinkViewDto>> _views;
    private readonly IQueryHandler<ListRedirectsQuery, IReadOnlyList<RedirectDto>> _redirects;
    private readonly IQueryHandler<ListSpecPresetsQuery, IReadOnlyList<SpecPresetDto>> _presets;
    private readonly IQueryHandler<ListThemesQuery, IReadOnlyList<ThemeDto>> _themes;
    private readonly IQueryHandler<GetNotificationSettingsQuery, NotificationSettingsDto> _notifications;
    private readonly IQueryHandler<GetSiteSettingsQuery, SiteSettingsDto> _site;
    private readonly IQueryHandler<ListPortfolioSnapshotsQuery, IReadOnlyList<ContentSnapshotDto>> _revisions;
    private readonly IQueryHandler<ListAuditQuery, Page<AuditEntryDto>> _audit;

    public ExportPortfolioHandler(
        IPortfolioRepository portfolios, ITechnologyRepository technologies, IWorkItemRepository work,
        IPageRepository pages, IThreadRepository threads, IDateTimeProvider clock,
        IQueryHandler<ListBinnedWorkQuery, IReadOnlyList<WorkItemSummaryDto>> bin,
        IQueryHandler<ListMediaAssetsQuery, Page<MediaAssetDto>> media,
        IQueryHandler<ListFeedbackQuery, Page<FeedbackAdminDto>> feedback,
        IQueryHandler<ListShareLinksQuery, IReadOnlyList<ShareLinkDto>> links,
        IQueryHandler<ListShareLinkViewsQuery, IReadOnlyList<ShareLinkViewDto>> views,
        IQueryHandler<ListRedirectsQuery, IReadOnlyList<RedirectDto>> redirects,
        IQueryHandler<ListSpecPresetsQuery, IReadOnlyList<SpecPresetDto>> presets,
        IQueryHandler<ListThemesQuery, IReadOnlyList<ThemeDto>> themes,
        IQueryHandler<GetNotificationSettingsQuery, NotificationSettingsDto> notifications,
        IQueryHandler<GetSiteSettingsQuery, SiteSettingsDto> site,
        IQueryHandler<ListPortfolioSnapshotsQuery, IReadOnlyList<ContentSnapshotDto>> revisions,
        IQueryHandler<ListAuditQuery, Page<AuditEntryDto>> audit)
    {
        _portfolios = portfolios;
        _technologies = technologies;
        _work = work;
        _pages = pages;
        _threads = threads;
        _clock = clock;
        _bin = bin;
        _media = media;
        _feedback = feedback;
        _links = links;
        _views = views;
        _redirects = redirects;
        _presets = presets;
        _themes = themes;
        _notifications = notifications;
        _site = site;
        _revisions = revisions;
        _audit = audit;
    }

    public async Task<Result<PortfolioExportDto>> Handle(ExportPortfolioQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<PortfolioExportDto>.Fail(portfolio.Error);
        var p = portfolio.Value;

        var names = await TechnologyNames.For(_technologies, p, ct);
        var work = (await _work.ListAll(p.Id, publishedOnly: false, ct))
            .Select(w => WorkItemProjection.ToOwnerDto(w)).ToList();
        var pages = (await _pages.ListByPortfolio(p.Id, publishedOnly: false, ct))
            .Select(page => PageMapper.ToDto(page, null, null, p.DefaultLocale)).ToList();
        var threads = (await _threads.ListByPortfolio(p.Id, ct))
            .Select(t => ThreadMapper.FromDomain(t, null, p.DefaultLocale)).ToList();

        var links = ValueOrEmpty(await _links.Handle(new ListShareLinksQuery(q.ActorId, q.PortfolioId), ct));
        var shareLinks = new List<ShareLinkExportDto>(links.Count);
        foreach (var link in links)
            shareLinks.Add(new ShareLinkExportDto(link,
                ValueOrEmpty(await _views.Handle(new ListShareLinkViewsQuery(q.ActorId, link.Id, ListShareLinkViewsHandler.MaxTake), ct))));

        var media = await Drain(page => _media.Handle(new ListMediaAssetsQuery(q.ActorId, null, page, PageSize), ct));
        var feedback = await Drain(page => _feedback.Handle(new ListFeedbackQuery(q.ActorId, q.PortfolioId, null, page, PageSize), ct));
        var audit = await Drain(page => _audit.Handle(new ListAuditQuery(q.ActorId, null, null, page, PageSize), ct));

        var notifications = await _notifications.Handle(new GetNotificationSettingsQuery(q.ActorId, q.PortfolioId), ct);
        var site = await _site.Handle(new GetSiteSettingsQuery(q.ActorId, q.PortfolioId), ct);

        return Result<PortfolioExportDto>.Ok(new PortfolioExportDto(
            _clock.UtcNow,
            PortfolioProjection.ToAdmin(p, names),
            work,
            ValueOrEmpty(await _bin.Handle(new ListBinnedWorkQuery(q.ActorId, q.PortfolioId), ct)),
            media,
            feedback,
            shareLinks,
            threads,
            pages,
            ValueOrEmpty(await _redirects.Handle(new ListRedirectsQuery(q.ActorId, q.PortfolioId), ct)),
            ValueOrEmpty(await _presets.Handle(new ListSpecPresetsQuery(q.ActorId, q.PortfolioId), ct)),
            ValueOrEmpty(await _themes.Handle(new ListThemesQuery(q.ActorId, q.PortfolioId), ct)),
            notifications.IsSuccess ? notifications.Value : null,
            site.IsSuccess ? site.Value : null,
            ValueOrEmpty(await _revisions.Handle(new ListPortfolioSnapshotsQuery(q.ActorId, q.PortfolioId), ct)),
            audit));
    }

    // A source the owner has nothing in answers not-found or empty; both mean "nothing to
    // export here", and an export that failed on an empty section would be an export nobody
    // could take.
    private static IReadOnlyList<T> ValueOrEmpty<T>(Result<IReadOnlyList<T>> result) =>
        result.IsSuccess ? result.Value : Array.Empty<T>();

    private static async Task<IReadOnlyList<T>> Drain<T>(Func<int, Task<Result<Page<T>>>> read)
    {
        var all = new List<T>();
        for (var number = 1; number <= MaxPages; number++)
        {
            var page = await read(number);
            if (page.IsFailure) break;
            all.AddRange(page.Value.Items);
            if (!page.Value.HasNext) break;
        }
        return all;
    }
}
