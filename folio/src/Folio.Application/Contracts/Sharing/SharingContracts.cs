namespace Folio.Application.Contracts;

/// <summary>
/// The only time a token is ever returned. Listing a link afterwards gives its label, its reach
/// and its view count, and no way to open it: the stored form is a hash, so there is nothing left
/// to show. Losing this means issuing a new link.
/// </summary>
public sealed record ShareLinkCreatedDto(Guid ShareLinkId, string Token, string Url);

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
    string? Headline = null, string? Bio = null);

/// <summary>What the visitor receives when a targeted link is opened.</summary>
public sealed record ShareLinkOpenedDto(
    string PortfolioSlug, string Lens, string? IntroMessage,
    IReadOnlyList<Guid> Highlighted, int ViewCount);
