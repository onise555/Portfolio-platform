using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Sharing;

namespace Folio.Application.Sharing;

/// <summary>
/// <paramref name="IncludesDrafts"/> and <paramref name="ScopedTo"/> are settable only here,
/// matching the aggregate: a link's reach is fixed at creation, so a link already sent to
/// somebody cannot quietly grow to show them more than it did when it was sent.
/// </summary>
/// <summary>
/// <paramref name="Focus"/> is the discipline the link leans toward. <c>ShareLink.Create</c> has
/// always accepted one; no command, request or endpoint ever passed it, so the field was written
/// only by a domain test. It was stored, indexed, and guarded by <c>ReferenceGuard</c> against the
/// discipline being deleted under it - every layer built except the two that connect it to a
/// caller and to a reader.
/// </summary>
public sealed record CreateShareLinkCommand(
    Guid ActorId, Guid PortfolioId, string Label, DateTimeOffset ExpiresAt,
    IReadOnlyList<Guid> HighlightedWorkItems, string? IntroMessage, string Lens,
    bool IncludesDrafts = false, Guid? ScopedTo = null, Guid? Focus = null,
    string? PrivateNote = null,
    // Which practices this link is about. Empty means all of them, which is what every link
    // created before this field existed meant and still means.
    IReadOnlyList<Guid>? Disciplines = null,
    IReadOnlyList<string>? Facets = null,
    IReadOnlyList<Guid>? Tags = null,
    // Who the owner is, for this reader. Both absent leaves the portfolio's own words standing.
    string? Headline = null,
    string? Bio = null)
    : ICommand<ShareLinkCreatedDto>;

public sealed class CreateShareLinkHandler : ICommandHandler<CreateShareLinkCommand, ShareLinkCreatedDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IShareLinkRepository _links;
    private readonly IDisciplineRepository _disciplines;
    private readonly IWorkItemRepository _work;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public CreateShareLinkHandler(
        IPortfolioRepository portfolios, IShareLinkRepository links,
        IDisciplineRepository disciplines, IWorkItemRepository work,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _links = links;
        _disciplines = disciplines;
        _work = work;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<ShareLinkCreatedDto>> Handle(CreateShareLinkCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<ShareLinkCreatedDto>.Fail(portfolio.Error);

        var lens = Mapping.ToEnum<AudienceLens>(c.Lens, "sharelink.lens");
        if (lens.IsFailure) return Result<ShareLinkCreatedDto>.Fail(lens.Error);

        // Checked rather than trusted: a focus naming a discipline that does not exist would sort
        // the listing by nothing and look like the feature working.
        if (c.Focus is { } wanted && await _disciplines.GetById(new DisciplineId(wanted), ct) is null)
            return Result<ShareLinkCreatedDto>.Fail(ApplicationErrors.DisciplineNotFound);

        // Built through the same factory a section's filter goes through, so a link cannot hold a
        // filter a section would have refused - a duplicated term, or more than twelve.
        var facets = new List<Domain.Work.Facets.FacetKind>();
        foreach (var name in c.Facets ?? Array.Empty<string>())
        {
            var kind = Mapping.ToEnum<Domain.Work.Facets.FacetKind>(name, "sharelink.facet");
            if (kind.IsFailure) return Result<ShareLinkCreatedDto>.Fail(kind.Error);
            facets.Add(kind.Value);
        }

        var filter = Domain.Work.WorkFilter.Create(
            facets,
            (c.Disciplines ?? Array.Empty<Guid>()).Select(d => new DisciplineId(d)).ToList(),
            (c.Tags ?? Array.Empty<Guid>()).Select(t => new TagId(t)).ToList());

        if (filter.IsFailure) return Result<ShareLinkCreatedDto>.Fail(filter.Error);

        // A link scoped to one piece has to be scoped to one of this portfolio's: anything else
        // mints a link that opens on nothing, or - worse - names somebody else's piece. Checked
        // here because reach is fixed at creation; no edit can change it afterwards.
        if (c.ScopedTo is { } scope)
        {
            var piece = await _work.GetById(new WorkItemId(scope), ct);
            if (piece is null || piece.PortfolioId != portfolio.Value.Id)
                return Result<ShareLinkCreatedDto>.Fail(new Error("sharelink.scope_unknown",
                    "A link can only be scoped to one of this portfolio's pieces; that one is not."));
        }

        var pitch = Pitch.Create(c.Headline, c.Bio);
        if (pitch.IsFailure) return Result<ShareLinkCreatedDto>.Fail(pitch.Error);

        var link = ShareLink.Create(portfolio.Value.Id, c.Label, c.ExpiresAt, _clock,
            c.HighlightedWorkItems.Select(id => new WorkItemId(id)).ToList(), c.IntroMessage, lens.Value,
            c.IncludesDrafts, c.ScopedTo is { } scoped ? new WorkItemId(scoped) : null,
            c.Focus is { } lean ? new DisciplineId(lean) : null,
            filter.Value, pitch.Value,
            // The author is taken from the actor rather than asked for. It is the one field here
            // the caller cannot get wrong, and a link is always created by whoever is signed in.
            new UserId(c.ActorId), c.PrivateNote);
        if (link.IsFailure) return Result<ShareLinkCreatedDto>.Fail(link.Error);

        _links.Add(link.Value.Link);
        await _uow.SaveChangesAsync(ct);

        return Result<ShareLinkCreatedDto>.Ok(new ShareLinkCreatedDto(
            link.Value.Link.Id.Value, link.Value.Plaintext, $"/s/{link.Value.Plaintext}",
            await EmptySections(portfolio.Value, filter.Value, c.IncludesDrafts, ct)));
    }

    /// <summary>
    /// The sections this link would open with nothing in them.
    ///
    /// <para>A filtered link only shows entries attributed to one of its practices, and
    /// attribution is per-entry and easy to leave off - so a link about film, sent to a festival,
    /// opens with an empty skills list because every skill happens to be attributed to backend or
    /// games. The filter is doing exactly what it was built to do and the page still reads as
    /// broken to whoever received it.</para>
    ///
    /// <para>Told at the moment the link is made, which is the only moment the owner can act on
    /// it. The alternative is finding out from the person they sent it to.</para>
    ///
    /// <para>Skills and history are read off the portfolio already in hand, so those cost no
    /// query. The work listing is asked for, and it is worth the one it costs: a link that opens
    /// with no work at all is the loudest version of this failure, not a lesser one, and the
    /// reason it was left out - that an owner looks at the listing before sending - was an
    /// assumption. It was wrong on the first real case. A film link filtered to film, with the
    /// only film piece still a draft, opened with an empty page and said nothing.</para>
    ///
    /// <para>Asking costs exactly one query in the case that warns: the repository counts first
    /// and returns without a second round trip when the count is zero.</para>
    ///
    /// <para><b>Skills and history only.</b> The first version also warned about education and
    /// certificates, and a test caught what that costs: those are credentials that mostly are not
    /// practice-specific, almost nobody attributes them, so every filtered link came back with
    /// three warnings and the warning stopped meaning anything. A notice that always appears is
    /// one nobody reads, and then the one that mattered is missed with it. These two are the ones
    /// an owner does attribute and a reader does judge.</para>
    /// </summary>
    private async Task<IReadOnlyList<string>?> EmptySections(
        Domain.Portfolios.Portfolio portfolio, Domain.Work.WorkFilter filter,
        bool includesDrafts, CancellationToken ct)
    {
        if (filter.Disciplines.Count == 0) return null;

        bool Admits(IReadOnlyList<DisciplineId> attributed) =>
            attributed.Any(filter.Disciplines.Contains);

        var empty = new List<string>();

        if (portfolio.Skills.Count > 0 && !portfolio.Skills.Any(s => Admits(s.Disciplines)))
            empty.Add("No skill is attributed to the practices this link is about, so it opens "
                      + "with an empty skills list. Attribute the relevant skills, or leave the "
                      + "link unfiltered.");

        if (portfolio.Experience.Count > 0 && !portfolio.Experience.Any(e => Admits(e.Disciplines)))
            empty.Add("No job is attributed to those practices, so the history is empty.");

        // One page of one, because the question is whether there is anything at all.
        var listing = await _work.ListByPortfolio(
            portfolio.Id, filter, publishedOnly: !includesDrafts, PageRequest.Of(1, 1), ct);

        if (listing.TotalCount == 0)
            empty.Add(includesDrafts
                ? "No work item is attributed to the practices this link is about, so it opens "
                  + "with an empty listing."
                : "No published work item is attributed to the practices this link is about, so "
                  + "it opens with an empty listing. Publish the relevant work, let the link "
                  + "include drafts, or leave it unfiltered.");

        return empty.Count == 0 ? null : empty;
    }
}

/// <summary>
/// Country and referrer are what the edge and the browser said, raw; the aggregate reduces them
/// to a code and a host. Both are optional because a request can carry neither.
/// </summary>
public sealed record OpenShareLinkCommand(string Token, string? Country = null, string? Referrer = null)
    : ICommand<ShareLinkOpenedDto>;

/// <summary>
/// A piece read through a link. Logged on its own row without touching the link's view count:
/// "opened three times" should mean three visits, not three pages of one visit.
/// </summary>
public sealed record RecordShareLinkPieceViewCommand(
    string Token, string WorkSlug, string? Country = null, string? Referrer = null) : ICommand<bool>;

public sealed class RecordShareLinkPieceViewHandler : ICommandHandler<RecordShareLinkPieceViewCommand, bool>
{
    private readonly IShareLinkRepository _links;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public RecordShareLinkPieceViewHandler(IShareLinkRepository links, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _links = links;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(RecordShareLinkPieceViewCommand c, CancellationToken ct)
    {
        var link = await _links.GetByToken(c.Token, ct);
        if (link is null) return Result<bool>.Fail(ApplicationErrors.ShareLinkNotFound);
        if (!link.IsActive(_clock))
            return Result<bool>.Fail(new Error("sharelink.inactive", "This link is expired or revoked."));

        _links.AddView(link.ViewOf(_clock, c.Country, c.Referrer, c.WorkSlug));
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class OpenShareLinkHandler : ICommandHandler<OpenShareLinkCommand, ShareLinkOpenedDto>
{
    private readonly IShareLinkRepository _links;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public OpenShareLinkHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _links = links;
        _portfolios = portfolios;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<ShareLinkOpenedDto>> Handle(OpenShareLinkCommand c, CancellationToken ct)
    {
        var link = await _links.GetByToken(c.Token, ct);
        if (link is null) return Result<ShareLinkOpenedDto>.Fail(ApplicationErrors.ShareLinkNotFound);

        var viewed = link.RecordView(_clock, c.Country, c.Referrer);
        if (viewed.IsFailure) return Result<ShareLinkOpenedDto>.Fail(viewed.Error);

        var portfolio = await _portfolios.GetById(link.PortfolioId, ct);
        if (portfolio is null) return Result<ShareLinkOpenedDto>.Fail(ApplicationErrors.PortfolioNotFound);

        // The log row and the count go in the same save: a view the count knows and the log does
        // not would be the first thing an owner noticed.
        _links.AddView(link.ViewOf(_clock, c.Country, c.Referrer));

        await _uow.SaveChangesAsync(ct);
        return Result<ShareLinkOpenedDto>.Ok(new ShareLinkOpenedDto(
            portfolio.Slug.Value, link.Lens.ToString(), link.IntroMessage,
            link.Highlighted.Select(h => h.Value).ToList(), link.ViewCount,
            link.Label, link.Pitch.Headline, link.ExpiresAt, link.IsPreview));
    }
}

public sealed record RevokeShareLinkCommand(Guid ActorId, Guid ShareLinkId) : ICommand<bool>;

public sealed record DeleteShareLinkCommand(Guid ActorId, Guid ShareLinkId) : ICommand<bool>;

public abstract class ShareLinkCommandHandler<TCommand> : ICommandHandler<TCommand, bool>
    where TCommand : ICommand<bool>
{
    protected IShareLinkRepository Links { get; }
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    protected ShareLinkCommandHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        Links = links;
        _portfolios = portfolios;
        _uow = uow;
    }

    protected abstract Guid ActorOf(TCommand command);
    protected abstract Guid LinkOf(TCommand command);
    protected abstract Result Apply(ShareLink link, TCommand command);

    public async Task<Result<bool>> Handle(TCommand command, CancellationToken ct)
    {
        var link = await Links.GetById(new ShareLinkId(LinkOf(command)), ct);
        if (link is null) return Result<bool>.Fail(ApplicationErrors.ShareLinkNotFound);

        var portfolio = await _portfolios.GetById(link.PortfolioId, ct);
        if (portfolio is null) return Result<bool>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != ActorOf(command))
            return Result<bool>.Fail(ApplicationErrors.PortfolioForbidden);

        var applied = Apply(link, command);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>Revoking keeps the row: the view history stays, the link stops working.</summary>
public sealed class RevokeShareLinkHandler : ShareLinkCommandHandler<RevokeShareLinkCommand>
{
    private readonly IDateTimeProvider _clock;

    public RevokeShareLinkHandler(
        IShareLinkRepository links, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(links, portfolios, uow) => _clock = clock;

    protected override Guid ActorOf(RevokeShareLinkCommand c) => c.ActorId;
    protected override Guid LinkOf(RevokeShareLinkCommand c) => c.ShareLinkId;
    protected override Result Apply(ShareLink link, RevokeShareLinkCommand c) => link.Revoke(_clock);
}

public sealed class DeleteShareLinkHandler : ShareLinkCommandHandler<DeleteShareLinkCommand>
{
    public DeleteShareLinkHandler(IShareLinkRepository links, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(links, portfolios, uow) { }

    protected override Guid ActorOf(DeleteShareLinkCommand c) => c.ActorId;
    protected override Guid LinkOf(DeleteShareLinkCommand c) => c.ShareLinkId;

    protected override Result Apply(ShareLink link, DeleteShareLinkCommand c)
    {
        Links.Remove(link);
        return Result.Ok();
    }
}
