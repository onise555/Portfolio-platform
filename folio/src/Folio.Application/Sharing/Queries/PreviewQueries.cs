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
///
/// <para><c>Language</c> on all three reads is the public routes' own contract (?lang=): the
/// translation when there is one, the owner's words when there is not. A share link sent to a
/// Georgian reader answered in English while the same pieces on the public site answered in
/// Georgian.</para>
public sealed record PreviewWorkItemQuery(string Token, string WorkSlug, string? Language = null) : IQuery<WorkItemDto>;

public sealed record PreviewPortfolioQuery(string Token, string? Language = null) : IQuery<IReadOnlyList<WorkItemSummaryDto>>;

/// <summary>
/// The person, as this link presents them.
///
/// <para>Opening a share link handed back a portfolio <em>slug</em>, so the recipient's next stop
/// was the public page - where nothing the link says applies. Every choice the owner made when
/// they created it survived only as far as the work listing: the sections came back in their
/// public order regardless of the lens, the skills came back whole regardless of the filter, and
/// the showcase pointed at items the link itself refuses to open. A link built for one job showed
/// a stranger the same page as everybody else, above the fold, before they scrolled.</para>
///
/// <para>So the tailoring has somewhere to land. This is the one read where a reader is known,
/// and it is the read the recipient actually opens on.</para>
/// </summary>
public sealed record PreviewProfileQuery(string Token, string? Language = null) : IQuery<PortfolioPublicDto>;

public sealed class PreviewWorkItemHandler : IQueryHandler<PreviewWorkItemQuery, WorkItemDto>
{
    private readonly IShareLinkRepository _links;
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IMediaAssetRepository _media;
    private readonly IDateTimeProvider _clock;

    public PreviewWorkItemHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios,
        IWorkItemRepository work, IMediaAssetRepository media, IDateTimeProvider clock)
    {
        _links = links;
        _portfolios = portfolios;
        _work = work;
        _media = media;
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

        // With the pictures, the clips and the posters the page names, as the public read sends
        // them: without them a shared case study drew its cover, its film and every image block
        // as an empty frame - the one page the owner sent on purpose.
        var media = await MediaRefs.Resolve(_media, item.MediaReferences(), ct);

        return Result<WorkItemDto>.Ok(WorkItemProjection.ToDto(item, lens: lens, language: q.Language, media: media));
    }
}

public sealed class PreviewPortfolioHandler
    : IQueryHandler<PreviewPortfolioQuery, IReadOnlyList<WorkItemSummaryDto>>
{
    private readonly IShareLinkRepository _links;
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IMediaAssetRepository _media;
    private readonly ITechnologyRepository _technologies;
    private readonly IDateTimeProvider _clock;

    public PreviewPortfolioHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios,
        IWorkItemRepository work, IMediaAssetRepository media, ITechnologyRepository technologies,
        IDateTimeProvider clock)
    {
        _links = links;
        _portfolios = portfolios;
        _work = work;
        _media = media;
        _technologies = technologies;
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
        var visible = ShareVisibility.Reachable(all, link.Value).ToList();

        // Each piece as the site's own work list sends it - cover, lead, facts, language: the
        // share page draws the same cards, and with the id alone it drew every one as a blank.
        var card = await WorkCards.For(visible, _media, _technologies, q.Language, ct);

        return Result<IReadOnlyList<WorkItemSummaryDto>>.Ok(
            Weighted(visible, link.Value.Focus).Select(card).ToList());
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

public sealed class PreviewProfileHandler : IQueryHandler<PreviewProfileQuery, PortfolioPublicDto>
{
    private readonly IShareLinkRepository _links;
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly ITechnologyRepository _technologies;
    private readonly IMediaAssetRepository _media;
    private readonly IDateTimeProvider _clock;

    public PreviewProfileHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios, IWorkItemRepository work,
        ITechnologyRepository technologies, IMediaAssetRepository media, IDateTimeProvider clock)
    {
        _links = links;
        _portfolios = portfolios;
        _work = work;
        _technologies = technologies;
        _media = media;
        _clock = clock;
    }

    public async Task<Result<PortfolioPublicDto>> Handle(PreviewProfileQuery q, CancellationToken ct)
    {
        var link = await PreviewAccess.Open(_links, q.Token, _clock, ct);
        if (link.IsFailure) return Result<PortfolioPublicDto>.Fail(link.Error);

        var portfolio = await _portfolios.GetById(link.Value.PortfolioId, ct);
        if (portfolio is null) return Result<PortfolioPublicDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var names = await TechnologyNames.For(_technologies, portfolio, ct);

        // The link's lens, which is the one place a reader identifies themselves. ToPublic has
        // accepted a lens since sections learned to carry one, and the only caller in the codebase
        // omitted it - so a section marked for engineers was shown to everybody, and the claim
        // both documents lead with had data behind it and no behaviour. AudienceLens.None is a
        // link that names no audience, and a reader nobody identified is shown everything.
        var lens = link.Value.Lens == AudienceLens.None ? (AudienceLens?)null : link.Value.Lens;

        var all = await _work.ListAll(portfolio.Id, publishedOnly: false, ct);
        var opened = ShareVisibility.Reachable(all, link.Value).ToList();
        var reachable = opened.Select(w => w.Id.Value).ToHashSet();

        // The evidence under each skill, resolved to links the reader can follow - only the pieces
        // this link opens, so a skill's proof cannot name a piece the link's own work route
        // answers 404 for. The public read resolves published pieces the same way.
        var refs = opened.ToDictionary(w => w.Id.Value, w => new WorkRefDto(w.Id.Value, w.Title, w.Slug.Value));

        // The pictures the page names - the portrait first - as the public read resolves them.
        // The answer named the avatar's id beside an empty media list, so the one page sent to a
        // particular reader was the one page with no face on it.
        var media = await MediaRefs.Resolve(_media, portfolio.MediaReferences(), ct);
        var dto = PortfolioProjection.ToPublic(portfolio, names, lens, media: media, work: refs, language: q.Language);

        var pitch = link.Value.Pitch;

        return Result<PortfolioPublicDto>.Ok(dto with
        {
            // Who the owner is, for this reader. The link could already choose the work, the
            // order, the sections and the skills, and then answered with one headline for
            // everybody - so a link that filtered the film work out still carried a headline
            // saying the person makes films. Each field falls back on its own: re-saying the
            // headline and leaving the bio is the common case, and the common case should not
            // require retyping two thousand characters to keep them.
            Headline = pitch.Headline ?? dto.Headline,
            Bio = pitch.Bio ?? dto.Bio,

            // The showcase is four ids the owner chose for the front of the public page, and it
            // was answered here unchanged. On a filtered link that meant the first thing the
            // recipient saw could be an item the link's own work endpoint answers 404 for: a
            // broken pointer if the reader is lucky, and the name of a practice the owner left
            // out of this link if they are not.
            Showcase = dto.Showcase.Where(reachable.Contains).ToList(),

            Skills = dto.Skills
                // A skill states the disciplines it was practised in, and until now nothing read
                // them. "C#" is the case the domain calls out: it is one entry, and it is the
                // Unity game as much as the API - so a link about backend that lists every skill
                // is listing the film tools next to them.
                //
                // A skill that names no discipline is dropped by a filtered link, not kept. The
                // domain is explicit that empty means unattributed rather than universal, so an
                // unattributed skill is not evidence for this link's claim - and keeping it would
                // reopen exactly the leak the filter exists to close, since an unlabelled skill
                // is precisely how a practice the owner meant to withhold gets through. The cost
                // is that an owner who never attributed anything sees a short list on a filtered
                // link. That is visible, and the fix is in their hands; a leak is neither.
                .Where(s => Admits(s.DisciplineIds))
                // And the proof under each skill is trimmed to work this link can open, for the
                // same reason the showcase is.
                .Select(s => s with
                {
                    Evidence = (s.Evidence ?? Array.Empty<Guid>()).Where(reachable.Contains).ToList(),

                    // Trimmed by the same rule as the ids. Only the ids were, so a filtered link
                    // could still print the title and address of a piece it hid - the resolved
                    // list is the one a reader actually sees.
                    EvidenceWork = (s.EvidenceWork ?? Array.Empty<WorkRefDto>()).Where(w => reachable.Contains(w.Id)).ToList(),
                })
                .ToList(),

            // And the history underneath them, by the same rule. Narrowing the work, the skills
            // and the sections and then printing the whole CV below is worse than not narrowing
            // at all: the owner believes the film work is hidden and the experience section names
            // it anyway. An entry that states no practice is dropped by a filtered link for the
            // reason an unattributed skill is - it is not evidence for this link's claim, and an
            // unlabelled row is exactly how a withheld practice gets through.
            Experience = dto.Experience.Where(e => Admits(e.DisciplineIds)).ToList(),
            Education = dto.Education.Where(e => Admits(e.DisciplineIds)).ToList(),
            Certificates = dto.Certificates.Where(c => Admits(c.DisciplineIds)).ToList(),
        });

        bool Admits(IReadOnlyList<Guid>? disciplines) =>
            link.Value.Filter.Disciplines.Count == 0
            || (disciplines ?? Array.Empty<Guid>())
                .Any(d => link.Value.Filter.Disciplines.Any(f => f.Value == d));
    }
}

/// <summary>
/// Which of a portfolio's work a link may reach.
///
/// <para>Stated once because it is asked in three places - the listing, the profile's showcase,
/// and the evidence under each skill - and three copies of a visibility rule is three chances for
/// one of them to be laxer than the others. A leak here is not a wrong number on a page; it is a
/// practice the owner deliberately left out of this link showing up anyway.</para>
/// </summary>
internal static class ShareVisibility
{
    public static IEnumerable<WorkItem> Reachable(IEnumerable<WorkItem> all, ShareLink link) =>
        all
            .Where(w => link.ScopedTo is not { } scoped || scoped == w.Id)
            .Where(w => w.State == PublicationState.Published || link.IncludesDrafts)
            // Which practices this link is about. Empty means all of them, which is what every
            // link created before the field existed still means.
            //
            // This is where the public page's invariant deliberately does not apply. There, every
            // practice keeps a representative, because the portfolio is a claim about who somebody
            // is and hiding a discipline by omission is a lie. A private link is a proposal for
            // one job. Tailoring a proposal is not concealment - and the system already allowed
            // ScopedTo, which shows exactly one item and hides everything else, so it permitted
            // total narrowing while forbidding selective narrowing. That was the wrong way round.
            //
            // Through WorkFilter.Matches rather than three Where clauses of its own: the domain
            // states "within a dimension the terms are alternatives; across dimensions they
            // narrow" in exactly one method, and a second transcription of it here would be free
            // to drift from the sentence it is meant to implement.
            .Where(link.Filter.Matches);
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
