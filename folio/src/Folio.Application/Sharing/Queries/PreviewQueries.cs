using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Sharing;
using Folio.Domain.Work;

namespace Folio.Application.Sharing;

/// <summary>
/// Reading unpublished work through a share link: the preview SPEC 11 marks critical.
///
/// <para><see cref="ShareLink.IncludesDrafts"/> and <see cref="ShareLink.ScopedTo"/> existed,
/// were stored, and were even reported in the API's own DTO - but nothing anywhere read them to
/// decide what a visitor may see. The link opened, handed back a portfolio slug, and the visitor
/// followed the ordinary public route, which refuses drafts. The capability was advertised and
/// could not happen.</para>
///
/// <para>Without this there is no way to show an unpublished case study to anyone: reviewing
/// work before publishing means publishing it first, which is what the draft state was for.</para>
/// </summary>
public sealed record PreviewWorkItemQuery(string Token, string WorkSlug) : IQuery<WorkItemDto>;

public sealed record PreviewPortfolioQuery(string Token) : IQuery<IReadOnlyList<WorkItemSummaryDto>>;

public sealed class PreviewWorkItemHandler : IQueryHandler<PreviewWorkItemQuery, WorkItemDto>
{
    private readonly IShareLinkRepository _links;
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IDateTimeProvider _clock;

    public PreviewWorkItemHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios,
        IWorkItemRepository work, IDateTimeProvider clock)
    {
        _links = links;
        _portfolios = portfolios;
        _work = work;
        _clock = clock;
    }

    public async Task<Result<WorkItemDto>> Handle(PreviewWorkItemQuery q, CancellationToken ct)
    {
        var link = await PreviewAccess.Open(_links, q.Token, _clock, ct);
        if (link.IsFailure) return Result<WorkItemDto>.Fail(link.Error);

        var portfolio = await _portfolios.GetById(link.Value.PortfolioId, ct);
        if (portfolio is null) return Result<WorkItemDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var item = await _work.GetBySlug(portfolio.Id, q.WorkSlug, ct);
        if (item is null) return Result<WorkItemDto>.Fail(ApplicationErrors.WorkNotFound);

        // A scoped link reaches one item. Answering not-found rather than forbidden for the
        // others, so a recipient cannot enumerate what else the portfolio contains.
        if (link.Value.ScopedTo is { } scoped && scoped != item.Id)
            return Result<WorkItemDto>.Fail(ApplicationErrors.WorkNotFound);

        // A published item needs no permission; a draft needs the link to say so.
        if (item.State != PublicationState.Published && !link.Value.IncludesDrafts)
            return Result<WorkItemDto>.Fail(ApplicationErrors.WorkNotFound);

        // The visitor projection, not the owner's. A share link is sent to somebody, and being
        // trusted with a draft is not the same as being trusted with a withheld prompt.
        //
        // And it carries the link's lens, which is the one place a reader identifies themselves:
        // an engineer opening an engineer's link sees the blocks written for them. ARCHITECTURE 18
        // item 34 - the lens shaped the CV and nothing else, so the claim that sections appear and
        // disappear between audiences had data behind it and no behaviour.
        var lens = link.Value.Lens == AudienceLens.None ? (AudienceLens?)null : link.Value.Lens;

        return Result<WorkItemDto>.Ok(WorkItemProjection.ToDto(item, lens: lens));
    }
}

public sealed class PreviewPortfolioHandler
    : IQueryHandler<PreviewPortfolioQuery, IReadOnlyList<WorkItemSummaryDto>>
{
    private readonly IShareLinkRepository _links;
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IDateTimeProvider _clock;

    public PreviewPortfolioHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios,
        IWorkItemRepository work, IDateTimeProvider clock)
    {
        _links = links;
        _portfolios = portfolios;
        _work = work;
        _clock = clock;
    }

    public async Task<Result<IReadOnlyList<WorkItemSummaryDto>>> Handle(
        PreviewPortfolioQuery q, CancellationToken ct)
    {
        var link = await PreviewAccess.Open(_links, q.Token, _clock, ct);
        if (link.IsFailure) return Result<IReadOnlyList<WorkItemSummaryDto>>.Fail(link.Error);

        var portfolio = await _portfolios.GetById(link.Value.PortfolioId, ct);
        if (portfolio is null)
            return Result<IReadOnlyList<WorkItemSummaryDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        // Everything, then filtered by what this link may reach - rather than two queries, so
        // the two rules live in one place and cannot disagree.
        var all = await _work.ListAll(portfolio.Id, publishedOnly: false, ct);

        var filter = link.Value.Filter;

        var visible = all
            .Where(w => link.Value.ScopedTo is not { } scoped || scoped == w.Id)
            .Where(w => w.State == PublicationState.Published || link.Value.IncludesDrafts)
            // Which practices this link is about. Empty means all of them, which is what every
            // link created before the field existed still means.
            //
            // This is where the public page's invariant deliberately does not apply. There, every
            // practice keeps a representative, because the portfolio is a claim about who somebody
            // is and hiding a discipline by omission is a lie. A private link is a proposal for
            // one job. Tailoring a proposal is not concealment - and the system already allowed
            // ScopedTo, which shows exactly one item and hides everything else, so it permitted
            // total narrowing while forbidding selective narrowing. That was the wrong way round.
            .Where(w => filter.Disciplines.Count == 0
                        || w.Disciplines.Any(d => filter.Disciplines.Contains(d)))
            .Where(w => filter.Facets.Count == 0
                        || w.Facets.Any(f => filter.Facets.Contains(f.Kind)))
            .Where(w => filter.Tags.Count == 0
                        || w.Tags.Any(t => filter.Tags.Contains(t)))
            .ToList();

        return Result<IReadOnlyList<WorkItemSummaryDto>>.Ok(
            Weighted(visible, link.Value.Focus)
                .Select(WorkItemProjection.ToSummary)
                .ToList());
    }

    /// <summary>
    /// The order a focused link is read in.
    ///
    /// <para><c>ShareLink.Focus</c> was written, stored, guarded by <c>ReferenceGuard</c> against a
    /// discipline being deleted under it, and asserted by a domain test - and read by nothing. A
    /// link created "leaning toward backend" came back in exactly the same order as one leaning
    /// nowhere, so the field was a promise the reader never received.</para>
    ///
    /// <para>Two sentences from ARCHITECTURE 02.5b govern this, and they pull against each other on
    /// purpose. A focused link gets <em>strong weight</em>, because the link is private and shaping
    /// it hard is legitimate. But <em>at least one representative of every other discipline
    /// survives</em> - stated there as an invariant, because hiding a discipline by omission is a
    /// lie and it destroys the argument the whole portfolio exists to make.</para>
    ///
    /// <para>So: the focused work first, then one representative of each other discipline, then
    /// everything else. A reader who never scrolls still sees that the other disciplines are there,
    /// which is the weaker of the two guarantees and the one that is easy to lose.</para>
    /// </summary>
    private static IEnumerable<Domain.Work.WorkItem> Weighted(
        List<Domain.Work.WorkItem> items, Domain.Common.DisciplineId? focus)
    {
        if (focus is not { } lean) return items;

        var focused = items.Where(w => w.Disciplines.Contains(lean)).ToList();
        var rest = items.Where(w => !w.Disciplines.Contains(lean)).ToList();

        // One per discipline, and each item counts for the first of its disciplines only - so a
        // cross-discipline piece does not fill two slots and crowd a third discipline out.
        var represented = new HashSet<Domain.Common.DisciplineId>();
        var representatives = new List<Domain.Work.WorkItem>();
        var remainder = new List<Domain.Work.WorkItem>();

        foreach (var item in rest)
        {
            if (item.Disciplines.Any(d => represented.Add(d))) representatives.Add(item);
            else remainder.Add(item);
        }

        return focused.Concat(representatives).Concat(remainder);
    }
}

internal static class PreviewAccess
{
    /// <summary>
    /// The link, if it is one a visitor may still use. Revocation and expiry are checked here
    /// rather than at each call site, because a preview that outlived its link is the whole
    /// thing the expiry was for.
    /// </summary>
    public static async Task<Result<ShareLink>> Open(
        IShareLinkRepository links, string token, IDateTimeProvider clock, CancellationToken ct)
    {
        var link = await links.GetByToken(token, ct);
        if (link is null) return Result<ShareLink>.Fail(ApplicationErrors.ShareLinkNotFound);

        // Not-found rather than a distinct "expired" code: to someone holding a dead token, the
        // difference between "never existed" and "existed and lapsed" is information.
        if (link.RevokedAt is not null || link.ExpiresAt <= clock.UtcNow)
            return Result<ShareLink>.Fail(ApplicationErrors.ShareLinkNotFound);

        return Result<ShareLink>.Ok(link);
    }
}
