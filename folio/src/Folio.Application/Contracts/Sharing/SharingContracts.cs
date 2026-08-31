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
    bool IncludesDrafts, Guid? ScopedTo);

/// <summary>What the visitor receives when a targeted link is opened.</summary>
public sealed record ShareLinkOpenedDto(
    string PortfolioSlug, string Lens, string? IntroMessage,
    IReadOnlyList<Guid> Highlighted, int ViewCount);
