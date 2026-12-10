using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

public sealed record GetWorkItemByIdQuery(Guid ActorId, Guid WorkItemId) : IQuery<WorkItemDto>;

/// <summary>
/// The owner's own copy of a piece, private steps included, with every file it points at
/// resolved (`media`) - the cover, the blocks' pictures, a film's clip - as the public read has
/// them. Without them the editor had an id for its cover and nothing to draw it from, and said
/// "No cover yet" over a piece that had one.
/// </summary>
public sealed class GetWorkItemByIdHandler : IQueryHandler<GetWorkItemByIdQuery, WorkItemDto>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IMediaAssetRepository _media;

    public GetWorkItemByIdHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IMediaAssetRepository media)
    {
        _work = work;
        _portfolios = portfolios;
        _media = media;
    }

    public async Task<Result<WorkItemDto>> Handle(GetWorkItemByIdQuery q, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForReader(_work, _portfolios, q.WorkItemId, q.ActorId, ct);
        if (loaded.IsFailure) return Result<WorkItemDto>.Fail(loaded.Error);
        var media = await MediaRefs.Resolve(_media, loaded.Value.MediaReferences(), ct);
        return Result<WorkItemDto>.Ok(WorkItemProjection.ToOwnerDto(loaded.Value, media));
    }
}

/// <summary>What the visitor asked for, or the address it moved to.</summary>
public sealed record PublicWorkItemResult(WorkItemDto? Item, string? MovedToSlug);

/// <summary>
/// <paramref name="Language"/> is the language the reader asked for, and null means the language
/// the item was written in.
///
/// <para>Translations round-tripped through the API and the database from the day they were
/// written, and nothing could ever read one back: <c>WorkItem.InLanguage</c> had no caller
/// anywhere in the system, and no route bound a language at all. The sitemap meanwhile advertised
/// <c>?lang=ka</c> alternates for every item that had a translation, so a crawler was being sent
/// to a URL that answered with the primary language - two addresses, one body, and an hreflang
/// insisting they differed.</para>
/// </summary>
public sealed record GetPublishedWorkItemQuery(string PortfolioSlug, string WorkSlug, string? Language = null)
    : IQuery<PublicWorkItemResult>;

public sealed class GetPublishedWorkItemHandler : IQueryHandler<GetPublishedWorkItemQuery, PublicWorkItemResult>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly ISlugRedirectStore _redirects;
    private readonly IMediaAssetRepository _media;
    private readonly IBinnedWorkItems _binned;

    public GetPublishedWorkItemHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work, ISlugRedirectStore redirects,
        IMediaAssetRepository media, IBinnedWorkItems binned)
    {
        _portfolios = portfolios;
        _work = work;
        _redirects = redirects;
        _media = media;
        _binned = binned;
    }

    public async Task<Result<PublicWorkItemResult>> Handle(GetPublishedWorkItemQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<PublicWorkItemResult>.Fail(ApplicationErrors.PortfolioNotFound);

        var item = await _work.GetBySlug(portfolio.Id, q.WorkSlug, ct);

        if (item is { State: PublicationState.Published })
        {
            // summarise: the case study page. BUILD-PLAN U8 - the board and the system notes move
            // to their own routes, and this read carries their size instead of their contents.
            var media = await MediaRefs.Resolve(_media, item.MediaReferences(), ct);
            return Result<PublicWorkItemResult>.Ok(
                new PublicWorkItemResult(
                    WorkItemProjection.ToDto(item, summarise: true, language: q.Language, media: media), null));
        }

        // SPEC 10.3: 410 for what was taken down, 404 for what was never up. Archiving files a
        // published item away; binning hides it behind the query filter, so the bin is asked
        // directly. Either way the slug was once public, and a reader - or a crawler deciding
        // whether to keep the page - is told it was taken down rather than that it never existed.
        // A draft that was binned answers not-found like any draft: nobody outside ever saw it.
        if (item is { State: PublicationState.Archived })
            return Result<PublicWorkItemResult>.Fail(ApplicationErrors.WorkGone);

        if (item is null
            && await _binned.GetBySlug(portfolio.Id, q.WorkSlug, ct) is { } binned
            && binned.State != PublicationState.Draft)
            return Result<PublicWorkItemResult>.Fail(ApplicationErrors.WorkGone);

        // Only a genuinely absent slug can be a rename; a draft was never reachable under it.
        //
        // This is the half that was missing. Renaming a work item raises WorkItemSlugChanged, an
        // outbox handler writes the redirect row, and the store can resolve it - and nothing ever
        // asked. Every link already sent to a renamed case study answered 404, while the same
        // rename on a portfolio answered 301, because the portfolio read has always done this.
        //
        // A case study is the thing people actually send. The portfolio read's own reason applies
        // here with more force: the link in someone's inbox still works, and a search engine
        // carries the ranking across instead of dropping the page.
        if (item is null)
        {
            var current = await _redirects.ResolveWorkItem(q.PortfolioSlug, q.WorkSlug, ct);
            if (current is not null)
                return Result<PublicWorkItemResult>.Ok(new PublicWorkItemResult(null, current));
        }

        return Result<PublicWorkItemResult>.Fail(ApplicationErrors.WorkNotFound);
    }
}

public sealed record ListWorkItemsQuery(
    Guid ActorId, Guid PortfolioId, string? Facets, string? DisciplineIds, string? TagIds,
    int? Page, int? Size, string? State = null, string? Text = null, string? Sort = null)
    : IQuery<Page<OwnerWorkItemSummaryDto>>;

public sealed class ListWorkItemsHandler : IQueryHandler<ListWorkItemsQuery, Page<OwnerWorkItemSummaryDto>>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;

    public ListWorkItemsHandler(IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<Page<OwnerWorkItemSummaryDto>>> Handle(ListWorkItemsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForEditor(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<Page<OwnerWorkItemSummaryDto>>.Fail(portfolio.Error);

        var filter = WorkFilterMapper.FromQuery(q.Facets, q.DisciplineIds, q.TagIds);
        if (filter.IsFailure) return Result<Page<OwnerWorkItemSummaryDto>>.Fail(filter.Error);

        PublicationState? state = null;
        if (!string.IsNullOrWhiteSpace(q.State))
        {
            if (!Enum.TryParse<PublicationState>(q.State.Trim(), ignoreCase: true, out var parsed)
                || !Enum.IsDefined(parsed))
                return Result<Page<OwnerWorkItemSummaryDto>>.Fail(new Error("filter.state",
                    $"A state is one of {string.Join(", ", Enum.GetNames<PublicationState>())}; leave it out for every state."));
            state = parsed;
        }

        // Words beyond the limit are dropped rather than refused, as search drops them: a long
        // phrase should narrow badly, not fail.
        var text = q.Text?.Trim();
        if (text is { Length: > WorkListNarrowing.MaxText }) text = text[..WorkListNarrowing.MaxText];

        var order = WorkListOrder.Published;
        if (!string.IsNullOrWhiteSpace(q.Sort)
            && (!Enum.TryParse(q.Sort.Trim(), ignoreCase: true, out order) || !Enum.IsDefined(order)))
            return Result<Page<OwnerWorkItemSummaryDto>>.Fail(new Error("filter.sort",
                "A list is sorted by published or updated; leave it out for published."));

        var page = await _work.ListByPortfolio(
            portfolio.Value.Id, filter.Value, publishedOnly: false, PageRequest.Of(q.Page, q.Size), ct,
            new WorkListNarrowing(state, text, order));

        // The card, and the SEO record the owner's per-piece SEO screen reads beside it.
        return Result<Page<OwnerWorkItemSummaryDto>>.Ok(page.Map(row => new OwnerWorkItemSummaryDto(
            WorkItemProjection.ToSummary(row),
            row.Seo is { } seo
                ? new SeoDto(seo.MetaTitle, seo.MetaDescription, seo.OgImage?.Value)
                : new SeoDto(null, null),
            (row.Translations ?? []).Select(t => t.Language).OrderBy(l => l, StringComparer.Ordinal).ToList(),
            row.UpdatedAt)
        { ReadyAt = row.ReadyAt, ReadyById = row.ReadyBy }));
    }
}

/// <summary><paramref name="Language"/> is the language the cards are read in; null is each piece's own.</summary>
public sealed record ListPublishedWorkQuery(
    string PortfolioSlug, string? Facets, string? DisciplineIds, string? TagIds, int? Page, int? Size,
    string? Language = null)
    : IQuery<Page<WorkItemSummaryDto>>;

public sealed class ListPublishedWorkHandler : IQueryHandler<ListPublishedWorkQuery, Page<WorkItemSummaryDto>>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;

    public ListPublishedWorkHandler(IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<Page<WorkItemSummaryDto>>> Handle(ListPublishedWorkQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<Page<WorkItemSummaryDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        var filter = WorkFilterMapper.FromQuery(q.Facets, q.DisciplineIds, q.TagIds);
        if (filter.IsFailure) return Result<Page<WorkItemSummaryDto>>.Fail(filter.Error);

        var page = await _work.ListByPortfolio(
            portfolio.Id, filter.Value, publishedOnly: true, PageRequest.Of(q.Page, q.Size), ct);

        return Result<Page<WorkItemSummaryDto>>.Ok(page.Map(r => WorkItemProjection.ToSummary(r, q.Language)));
    }
}

// SPEC 19: a Georgian version per work item, optional. The English on the item itself is the
// primary language, so a missing translation falls back rather than failing.

public sealed record SetTranslationCommand(
    Guid ActorId, Guid WorkItemId, string Language, string Title, string Summary) : ICommand<bool>;

public sealed record RemoveTranslationCommand(
    Guid ActorId, Guid WorkItemId, string Language) : ICommand<bool>;

public sealed class SetTranslationHandler : ICommandHandler<SetTranslationCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public SetTranslationHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SetTranslationCommand c, CancellationToken ct)
    {
        var item = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (item.IsFailure) return Result<bool>.Fail(item.Error);

        var translation = Translation.Create(c.Language, c.Title, c.Summary);
        if (translation.IsFailure) return Result<bool>.Fail(translation.Error);

        var set = item.Value.SetTranslation(translation.Value);
        if (set.IsFailure) return Result<bool>.Fail(set.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class RemoveTranslationHandler : ICommandHandler<RemoveTranslationCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public RemoveTranslationHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RemoveTranslationCommand c, CancellationToken ct)
    {
        var item = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (item.IsFailure) return Result<bool>.Fail(item.Error);

        var removed = item.Value.RemoveTranslation(c.Language);
        if (removed.IsFailure) return Result<bool>.Fail(removed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

// BUILD-PLAN A12. Offered alongside the page/size list rather than replacing it: an existing
// client keeps working, and a client that cares about correctness under concurrent publishing
// has a stable path. Both read the same filtered query.

public sealed record ListPublishedWorkByCursorQuery(
    string PortfolioSlug, string? Facets, string? DisciplineIds, string? TagIds,
    string? Cursor, int? Size, string? Language = null) : IQuery<CursorPage<WorkItemSummaryDto>>;

public sealed class ListPublishedWorkByCursorHandler
    : IQueryHandler<ListPublishedWorkByCursorQuery, CursorPage<WorkItemSummaryDto>>
{
    public const int DefaultSize = 20;
    public const int MaxSize = 100;

    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;

    public ListPublishedWorkByCursorHandler(IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<CursorPage<WorkItemSummaryDto>>> Handle(
        ListPublishedWorkByCursorQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<CursorPage<WorkItemSummaryDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        var filter = WorkFilterMapper.FromQuery(q.Facets, q.DisciplineIds, q.TagIds);
        if (filter.IsFailure) return Result<CursorPage<WorkItemSummaryDto>>.Fail(filter.Error);

        var size = Math.Clamp(q.Size ?? DefaultSize, 1, MaxSize);

        // A cursor that cannot be read starts from the beginning. It is what a stale bookmark
        // produces, and a 400 there helps nobody.
        var after = WorkCursor.Decode(q.Cursor);

        var (items, hasMore) = await _work.ListAfter(portfolio.Id, filter.Value, after, size, ct);

        // Null on the last page, which is how a client knows to stop without a total it would
        // need a second query to compute.
        var next = hasMore && items.Count > 0
            ? new WorkCursor(items[^1].PublishedAt ?? DateTimeOffset.MinValue, items[^1].Slug.Value).Encode()
            : null;

        return Result<CursorPage<WorkItemSummaryDto>>.Ok(new CursorPage<WorkItemSummaryDto>(
            items.Select(w =>
            {
                var text = w.InLanguage(q.Language);
                return WorkItemProjection.ToSummary(w) with { Title = text.Title, Summary = text.Summary, PrimaryLanguage = text.Language };
            }).ToList(), next));
    }
}
