namespace Folio.Application.Contracts;

/// <summary>
/// The only time a token is ever returned. Listing a link afterwards gives its label, its reach
/// and its view count, and no way to open it: the stored form is a hash, so there is nothing left
/// to show. Losing this means issuing a new link.
/// </summary>
/// <summary>
/// The link, and anything the owner should know before they send it.
///
/// <para><paramref name="Warnings"/> is the difference between finding out now and finding out
/// from a recruiter. A link filtered to a practice nothing is attributed to opens with an empty
/// skills list, an empty history, or both - the filter is working exactly as designed, and the
/// page still looks broken to whoever it was sent to. Attribution is per-entry and easy to leave
/// off, so this is not a rare mistake; it is the ordinary one.</para>
///
/// <para>Read off the portfolio the handler already loaded, so it costs nothing. Work items are
/// not checked here for that reason - they would need their own query, and the listing behind the
/// link is the one thing an owner does look at before sending it.</para>
/// </summary>
public sealed record ShareLinkCreatedDto(
    Guid ShareLinkId, string Token, string Url, IReadOnlyList<string>? Warnings = null);

public sealed record ShareLinkDto(
    Guid Id, string Label, string Lens, string? IntroMessage,
    IReadOnlyList<Guid> Highlighted, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt, int ViewCount, DateTimeOffset? LastViewedAt, bool IsActive,
    bool IncludesDrafts, Guid? ScopedTo,
    // Three fields the aggregate has always carried and no reader ever saw. Focus decides the
    // order of the listing behind the link, so an owner comparing two links needs it; CreatedBy
    // and PrivateNote are the owner's own notes about who a link went to and why.
    Guid? Focus = null, Guid? CreatedBy = null, string? PrivateNote = null,
    // What this link says the owner is, when it re-says it at all. Returned for the same reason
    // Focus is: an owner holding six links needs to see which one made which case, and an editor
    // that cannot read a field back is one PUT away from carrying a null over the owner's own
    // words. Null in either means the portfolio's own headline or bio is what the reader gets.
    string? Headline = null, string? Bio = null,
    // Which practices, kinds and tags the link narrows the work to - set at creation, never
    // readable until now, so an owner could not tell two links with the same label apart.
    WorkFilterDto? Filter = null);

/// <summary>
/// One opening, for the owner. Country is an ISO code or null; the referrer is a host or null;
/// workSlug names the piece that was read, or is null for the link itself. There is no address
/// and no user agent to show, because none was kept (SPEC §4.4).
/// </summary>
public sealed record ShareLinkViewDto(
    DateTimeOffset OpenedAt, string Lens, string? Country, string? ReferrerHost, string? WorkSlug,
    // The piece's title, so the opens list reads "read Signal Loss" rather than a slug; null when
    // the link itself was opened, or the piece has since been deleted.
    string? WorkTitle = null);

/// <summary>What the visitor receives when a targeted link is opened.</summary>
public sealed record ShareLinkOpenedDto(
    string PortfolioSlug, string Lens, string? IntroMessage,
    IReadOnlyList<Guid> Highlighted, int ViewCount,
    // What the page says about itself: the pitch's headline for the header, and when the link
    // stops working. Not the link's label: the owner names a link for their own list, and the
    // form promises them that "the reader never sees it" - so it never leaves for the reader's
    // browser either.
    string? Headline = null, DateTimeOffset? ExpiresAt = null,
    // A draft preview the owner opened from the editor, not a link anybody was sent: the page says
    // "preview" instead of "sent by", and shows the one piece it is scoped to.
    bool IsPreview = false);

/// <summary>A draft preview: the token, the address to open, and when it stops working (a day after).</summary>
public sealed record DraftPreviewDto(string Token, string Url, DateTimeOffset ExpiresAt);

/// <summary>
/// Whether a share token opens, asked without opening it: for the server that renders /s/{token},
/// so it can answer a real 404 or 410 before drawing a page, without the check counting as a view.
/// </summary>
public sealed record ShareLinkStatusDto(bool Active);
