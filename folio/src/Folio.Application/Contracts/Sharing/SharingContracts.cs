namespace Folio.Application.Contracts;

public sealed record ShareLinkCreatedDto(Guid ShareLinkId, string Token, string Url);

public sealed record ShareLinkDto(
    Guid Id, string Label, string Token, string Lens, string? IntroMessage,
    IReadOnlyList<Guid> Highlighted, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt, int ViewCount, DateTimeOffset? LastViewedAt, bool IsActive);

/// <summary>What the visitor receives when a targeted link is opened.</summary>
public sealed record ShareLinkOpenedDto(
    string PortfolioSlug, string Lens, string? IntroMessage,
    IReadOnlyList<Guid> Highlighted, int ViewCount);
