using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Domain.Sharing;

public sealed class ShareLink : AggregateRoot<ShareLinkId>
{
#pragma warning disable CS8618 // EF Core materialization
    private ShareLink() { }
#pragma warning restore CS8618

    public const int MaxHighlighted = 10;

    private readonly List<WorkItemId> _highlighted = new();

    private ShareLink(
        ShareLinkId id, PortfolioId portfolioId, ShareToken token, string label,
        DateTimeOffset expiresAt, string? introMessage, AudienceLens lens, bool includesDrafts,
        WorkItemId? scopedTo, DisciplineId? focus, WorkFilter filter, Pitch pitch,
        UserId? createdBy, string? privateNote,
        DateTimeOffset createdAt) : base(id)
    {
        PortfolioId = portfolioId;
        Token = token;
        Label = label;
        ExpiresAt = expiresAt;
        IntroMessage = introMessage;
        Focus = focus;
        Filter = filter;
        Pitch = pitch;
        CreatedBy = createdBy;
        PrivateNote = privateNote;
        Lens = lens;
        IncludesDrafts = includesDrafts;
        ScopedTo = scopedTo;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// Which practices this link is about. Empty means all of them.
    ///
    /// <para><c>Focus</c> leans the order and hides nothing, which is the right rule for the
    /// public page and too weak for a private one. Sending a portfolio to a game studio meant
    /// choosing between showing everything - film included - or <c>ScopedTo</c>, which shows
    /// exactly one item. The system allowed total narrowing and forbade selective narrowing,
    /// which is the wrong way round.</para>
    ///
    /// <para>A <c>WorkFilter</c> rather than a list of disciplines, because that type already
    /// exists, already carries facets and tags as well, is already what a portfolio section
    /// filters by, and is already translated into SQL against the projection tables. Nothing new
    /// is built here; a mechanism that was reachable from one place is now reachable from two.</para>
    ///
    /// <para>The public page keeps its invariant - every practice keeps a representative, because
    /// a portfolio is a claim about who somebody is. A private link is a proposal for one job,
    /// and tailoring a proposal is not concealment.</para>
    /// </summary>
    public WorkFilter Filter { get; private set; } = WorkFilter.All;

    /// <summary>
    /// Who the owner is, for this reader. Silent by default, and then the portfolio's own
    /// headline and bio stand - which is what every link written before this field existed
    /// still means.
    ///
    /// <para>The filter could already leave a whole practice out of a link while the headline
    /// above it went on naming that practice to everybody. Choosing the work and not the sentence
    /// introducing it is half a tailoring, and it is the visible half that was missing.</para>
    /// </summary>
    public Pitch Pitch { get; private set; } = Pitch.None;

    public PortfolioId PortfolioId { get; private set; }
    public ShareToken Token { get; private set; }
    public string Label { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? IntroMessage { get; private set; }
    public AudienceLens Lens { get; private set; }
    public int ViewCount { get; private set; }
    public DateTimeOffset? LastViewedAt { get; private set; }

    /// <summary>
    /// Whether this link can see unpublished work.
    ///
    /// <para>This is how a piece that is not finished gets shown to one named person: a client who
    /// needs to see the current cut, a studio asking what is on the bench right now. Everyone else
    /// still sees only what has been published.</para>
    ///
    /// <para>Fixed at creation, like <see cref="ScopedTo"/>, and never changed by
    /// <see cref="Update"/>. Widening what a link already sent can see is not an edit to that
    /// link, it is a new link: the recipient agreed to nothing, and the owner would be handing
    /// out access to drafts through a URL they no longer remember sending.</para>
    /// </summary>
    public bool IncludesDrafts { get; private set; }

    /// <summary>
    /// The discipline this link leans toward. ARCHITECTURE 02.5: sending a link for a C# role
    /// should put the backend first <em>without the game and the film disappearing</em> - it
    /// changes the weight, never the contents.
    ///
    /// <para>That distinction is the whole point. Hiding a discipline by omission is a lie about
    /// who the person is, and it destroys the one argument this portfolio exists to make.</para>
    /// </summary>
    public DisciplineId? Focus { get; private set; }

    /// <summary>Who minted it. A link is somebody's outreach, and the list is only prunable
    /// when it says whose.</summary>
    public UserId? CreatedBy { get; private set; }

    /// <summary>
    /// The owner's own note - "met at the meetup, wants backend". Never rendered to the
    /// recipient: it is the reason the link was sent, not part of what was sent.
    /// </summary>
    public string? PrivateNote { get; private set; }

    /// <summary>A taxonomy merge: the link's filter names the surviving tag instead.</summary>
    public bool RepointTag(TagId from, TagId into)
    {
        var next = Filter.WithTag(from, into);
        if (ReferenceEquals(next, Filter)) return false;
        Filter = next;
        return true;
    }

    /// <summary>A taxonomy merge: the link's focus and filter name the surviving discipline instead.</summary>
    public bool RepointDiscipline(DisciplineId from, DisciplineId into)
    {
        var changed = false;
        if (Focus == from)
        {
            Focus = into;
            changed = true;
        }

        var next = Filter.WithDiscipline(from, into);
        if (!ReferenceEquals(next, Filter))
        {
            Filter = next;
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// The single work item this link shows, or null for the whole portfolio.
    ///
    /// <para>A scoped link answers one question - here is the piece you asked about - without
    /// putting the rest of the portfolio in front of someone who did not ask for it. Fixed at
    /// creation for the same reason as <see cref="IncludesDrafts"/>: a link that quietly grew from
    /// one item to everything is a link the recipient never accepted.</para>
    /// </summary>
    public WorkItemId? ScopedTo { get; private set; }

    /// <summary>
    /// A draft preview rather than a link the owner sends: one piece, drafts included, a day
    /// long, minted from the editor to look at a piece before publishing it. Kept out of the
    /// owner's share-link list and out of the CV cap, because nobody was sent it - and a list of
    /// "the links I sent" that filled with every preview the editor opened would stop being one.
    /// </summary>
    public bool IsPreview { get; private set; }

    /// <summary>How long a draft preview lasts: long enough to read on a phone, short enough to go stale.</summary>
    public static readonly TimeSpan PreviewLifetime = TimeSpan.FromHours(24);

    /// <summary>
    /// A preview of one piece, drafts included, for <see cref="PreviewLifetime"/>. Built through
    /// <see cref="Create"/>, so it is an ordinary link to every route that opens one - the public
    /// share routes accept it with no second path to keep in step.
    /// </summary>
    public static Result<IssuedShareLink> ForPreview(
        PortfolioId portfolioId, WorkItemId piece, IDateTimeProvider clock, UserId createdBy)
    {
        var issued = Create(portfolioId, "Draft preview", clock.UtcNow.Add(PreviewLifetime), clock,
            includesDrafts: true, scopedTo: piece, createdBy: createdBy);
        if (issued.IsFailure) return issued;

        issued.Value.Link.IsPreview = true;
        return issued;
    }

    public IReadOnlyList<WorkItemId> Highlighted => _highlighted;

    public static Result<IssuedShareLink> Create(
        PortfolioId portfolioId, string label, DateTimeOffset expiresAt, IDateTimeProvider clock,
        IReadOnlyList<WorkItemId>? highlighted = null, string? introMessage = null,
        AudienceLens lens = AudienceLens.None, bool includesDrafts = false,
        WorkItemId? scopedTo = null,
        DisciplineId? focus = null, WorkFilter? filter = null, Pitch? pitch = null,
        UserId? createdBy = null, string? privateNote = null)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Trim().Length > 80)
            return Result<IssuedShareLink>.Fail(new Error("sharelink.label", "Label is required (max 80 chars)."));
        if (expiresAt <= clock.UtcNow)
            return Result<IssuedShareLink>.Fail(new Error("sharelink.expiry", "Expiry must be in the future."));
        if (introMessage is { Length: > 500 })
            return Result<IssuedShareLink>.Fail(new Error("sharelink.intro_long", "Intro message exceeds 500 characters."));

        var items = highlighted ?? Array.Empty<WorkItemId>();
        if (items.Count > MaxHighlighted)
            return Result<IssuedShareLink>.Fail(new Error("sharelink.highlight_limit",
                $"At most {MaxHighlighted} items can be highlighted."));
        if (items.Distinct().Count() != items.Count)
            return Result<IssuedShareLink>.Fail(new Error("sharelink.highlight_duplicate",
                "Highlighted items must be unique."));

        var (stored, plaintext) = ShareToken.Generate();

        var link = new ShareLink(ShareLinkId.New(), portfolioId, stored,
            label.Trim(), expiresAt, introMessage?.Trim(), lens, includesDrafts, scopedTo,
            focus, filter ?? WorkFilter.All, pitch ?? Pitch.None, createdBy,
            string.IsNullOrWhiteSpace(privateNote) ? null : privateNote.Trim(),
            clock.UtcNow);
        link._highlighted.AddRange(items);

        // The plaintext travels back with the link because this is the only moment it exists.
        // Returning the aggregate alone would leave the caller holding a link nobody can open.
        return Result<IssuedShareLink>.Ok(new IssuedShareLink(link, plaintext));
    }

    /// <summary>
    /// Re-aims an existing link without minting a new token, so a URL already sent keeps working.
    /// A revoked link stays revoked: editing must not be a way to quietly bring one back.
    ///
    /// <para>Reach is not editable here. <see cref="IncludesDrafts"/> and <see cref="ScopedTo"/>
    /// are set once at creation and left alone, because widening what an already-sent link can see
    /// is not an edit, it is a new link. Narrowing is not offered either: it would leave the owner
    /// believing a link was pulled back when the recipient has already seen everything.</para>
    /// </summary>
    public Result Update(
        string label, DateTimeOffset expiresAt, IDateTimeProvider clock,
        IReadOnlyList<WorkItemId> highlighted, string? introMessage, AudienceLens lens,
        Pitch? pitch = null, string? privateNote = null)
    {
        if (RevokedAt is not null)
            return Result.Fail(new Error("sharelink.revoked", "A revoked link cannot be edited."));

        if (string.IsNullOrWhiteSpace(label) || label.Trim().Length > 80)
            return Result.Fail(new Error("sharelink.label", "Label is required (max 80 chars)."));

        if (expiresAt <= clock.UtcNow)
            return Result.Fail(new Error("sharelink.expiry", "Expiry must be in the future."));

        if (introMessage is { Length: > 500 })
            return Result.Fail(new Error("sharelink.intro_long", "Intro message exceeds 500 characters."));

        if (highlighted.Count > MaxHighlighted)
            return Result.Fail(new Error("sharelink.highlight_limit",
                $"At most {MaxHighlighted} items can be highlighted."));

        if (highlighted.Distinct().Count() != highlighted.Count)
            return Result.Fail(new Error("sharelink.highlight_duplicate", "Highlighted items must be unique."));

        var copy = highlighted.ToList();

        Label = label.Trim();
        ExpiresAt = expiresAt;
        IntroMessage = introMessage?.Trim();
        Lens = lens;
        // Null is "leave it alone", not "clear it". Every other field here is replaced outright,
        // and this one cannot be: an editor that re-sends a link to change its expiry has no
        // reason to carry the pitch, and losing the owner's own words to a payload that simply
        // omitted them is a worse failure than being unable to blank it in one call. Pitch.None
        // is how it is deliberately silenced.
        if (pitch is not null) Pitch = pitch;
        // The owner's own note about who the link went to, on the same rule: null leaves it, and
        // an empty string is how it is cleared on purpose.
        if (privateNote is not null) PrivateNote = string.IsNullOrWhiteSpace(privateNote) ? null : privateNote.Trim();
        _highlighted.Clear();
        _highlighted.AddRange(copy);

        return Result.Ok();
    }

    public bool IsActive(IDateTimeProvider clock) => RevokedAt is null && ExpiresAt > clock.UtcNow;

    /// <summary>
    /// Forgets a work item this link used to highlight, because that item no longer exists.
    ///
    /// <para>Deliberately not <see cref="Update"/>. That method refuses a revoked link and demands
    /// an expiry in the future, which are the right rules for an owner editing a link and exactly
    /// the wrong ones for a cleanup: an expired link still holds the dangling id, and a cleanup
    /// that can be refused is a cleanup that leaves corruption behind. Returns whether anything
    /// changed, so a caller can avoid writing a row it did not touch.</para>
    /// </summary>
    public bool DropHighlight(WorkItemId workItemId) => _highlighted.Remove(workItemId);

    public Result Revoke(IDateTimeProvider clock)
    {
        if (RevokedAt is not null)
            return Result.Fail(new Error("sharelink.revoked", "Link is already revoked."));
        RevokedAt = clock.UtcNow;
        return Result.Ok();
    }

    public Result RecordView(IDateTimeProvider clock, string? country = null, string? referrer = null)
    {
        if (!IsActive(clock))
            return Result.Fail(new Error("sharelink.inactive", "This link is expired or revoked."));
        ViewCount++;
        LastViewedAt = clock.UtcNow;
        Raise(new ShareLinkOpened(Id, PortfolioId, clock.UtcNow,
            ShareLinkView.NormaliseCountry(country), ShareLinkView.NormaliseReferrer(referrer)));
        return Result.Ok();
    }

    /// <summary>
    /// The row for the view log, built here so the aggregate's normalisation is the only one.
    /// A piece read through the link names its slug; the link itself names none.
    /// </summary>
    public ShareLinkView ViewOf(IDateTimeProvider clock, string? country, string? referrer, string? workSlug = null) =>
        new(Id, PortfolioId, clock.UtcNow, Lens, country, referrer, workSlug);
}

/// <summary>
/// A newly issued link and the one and only sight of its token.
///
/// <para>A pair rather than a property on the aggregate: a token that lived on the object would
/// be loaded on every read and would end up in a log, a projection or a debugger window. The
/// plaintext exists on the way out of <see cref="ShareLink.Create"/> and nowhere else.</para>
/// </summary>
public sealed record IssuedShareLink(ShareLink Link, string Plaintext);
