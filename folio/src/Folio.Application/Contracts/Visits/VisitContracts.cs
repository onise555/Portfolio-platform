namespace Folio.Application.Contracts;

/// <summary>One page in a batch. <paramref name="At"/> defaults to the moment the batch arrives.</summary>
public sealed record PageVisitDto(string Path, int DwellMs, int MaxScroll, DateTimeOffset? At = null);

/// <summary>One thing the visitor did. Kind is an <c>InteractionKind</c> name.</summary>
public sealed record InteractionEventDto(string Kind, string? Subject = null, int? Value = null, DateTimeOffset? At = null);

public sealed record UtmDto(string? Source, string? Medium, string? Campaign);

/// <summary>
/// A session as the owner sees it. Everything here is a bucket, a count or a path; there is no
/// field a person could be recognised by, which is SPEC 4.3's "PII-ს არ ეხება" made into a type.
/// </summary>
public sealed record VisitSessionDto(
    Guid Id, string SessionId, DateTimeOffset StartedAt, DateTimeOffset LastSeenAt,
    string? Country, string Device, string Viewport, string? Connection,
    string? ReferrerHost, UtmDto? Utm, bool IsReturning,
    int PagesRead, int TotalDwellMs, int CaseStudiesRead, bool CvDownloaded, bool ChatEngaged,
    double Score, DateTimeOffset? HighIntentRaisedAt,
    IReadOnlyList<PageVisitDto> Path);
