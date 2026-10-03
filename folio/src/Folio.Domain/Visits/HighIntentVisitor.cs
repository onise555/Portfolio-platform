using Folio.Domain.Common;

namespace Folio.Domain.Visits;

/// <summary>
/// A visitor crossed the engagement threshold. SPEC 4.2: raised once per session, the first time.
///
/// <para>Everything the notification sentence needs travels on the event, so the handler does not
/// have to re-read a session that the retention job may since have deleted. None of it identifies
/// a person: a country, a referring host, minutes, a count, a flag and a path.</para>
/// </summary>
public sealed record HighIntentVisitor(
    PortfolioId PortfolioId,
    string SessionId,
    string? Country,
    string? ReferrerHost,
    int Minutes,
    int CaseStudiesRead,
    bool CvDownloaded,
    string? CurrentPath,
    DateTimeOffset OccurredAt) : IDomainEvent;
