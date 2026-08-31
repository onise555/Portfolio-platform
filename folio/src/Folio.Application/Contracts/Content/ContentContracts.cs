namespace Folio.Application.Contracts;

/// <summary>
/// One revision, as something to choose between. The payload is not here: it is the whole item in
/// JSON, nothing renders it, and choosing a version is done by when it was made and what it was
/// called. <c>PayloadBytes</c> is included only so a history page can say how large the archive is
/// getting without fetching it.
/// </summary>
public sealed record ContentSnapshotDto(
    Guid Id, int Revision, string? Label, DateTimeOffset CreatedAt, Guid AuthorId, int PayloadBytes);
