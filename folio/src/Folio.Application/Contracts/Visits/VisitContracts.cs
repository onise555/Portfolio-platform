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

public sealed record RollupEntryDto(string Key, int Count);

/// <summary>One day's numbers, read from the rollup table.</summary>
public sealed record VisitDayDto(
    DateOnly Date, int Visits, int UniqueSessions, int CvDownloads, int AvgDwellMs, DateTimeOffset ComputedAt);

/// <summary>
/// The window the owner asked for, totalled, with the top lists merged across its days and the
/// per-day series for a chart. Built from rollups only, so it answers the same whether the raw
/// sessions behind it still exist or have passed the retention window.
/// </summary>
public sealed record VisitSummaryDto(
    int Days, DateOnly From, DateOnly To,
    int Visits, int UniqueSessions, int CvDownloads, int AvgDwellMs,
    IReadOnlyList<RollupEntryDto> TopPages,
    IReadOnlyList<RollupEntryDto> TopReferrers,
    IReadOnlyList<RollupEntryDto> Countries,
    IReadOnlyList<VisitDayDto> Series);

/// <summary>
/// What the live stream carries for one ingested batch: the page, the country, the device
/// bucket and the score. Nothing that names a visitor, and nothing that is stored.
/// </summary>
public sealed record VisitPulse(
    Guid PortfolioId, string Path, string? Country, string Device, double Score, bool HighIntent, DateTimeOffset At);
