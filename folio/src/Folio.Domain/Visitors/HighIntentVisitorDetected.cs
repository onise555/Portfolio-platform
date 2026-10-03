using Folio.Domain.Common;

namespace Folio.Domain.Visitors;

/// <summary>
/// A visitor crossed the engagement threshold SPEC 4.2 describes, and the owner should know now.
///
/// <para>This is the seam between the visitor module and the notifications. The module that
/// computes the score raises it; the handler on the other side turns it into SPEC 4.2's one
/// sentence - "High intent: Berlin, from LinkedIn, 8 min, 3 case studies, downloaded the CV, now
/// on Subtitle Translator" - and the owner's settings decide where it goes. Everything the
/// sentence needs travels in the event, so the handler reads no visitor table and the module can
/// keep its own shape.</para>
///
/// <para>What is deliberately not here: an IP address, a fingerprint, a session key. SPEC 4.1
/// collects the country from a header and keeps nothing that identifies the person, and SPEC 4.4
/// says anonymous visitors are not deanonymised. A notification is a copy of whatever it carries,
/// delivered to a phone, so it carries only what the sentence says.</para>
/// </summary>
public sealed record HighIntentVisitorDetected(
    PortfolioId PortfolioId,
    string? SessionCountry,
    string? ReferrerHost,
    int Minutes,
    int CaseStudiesRead,
    bool CvDownloaded,
    string? CurrentPath,
    DateTimeOffset OccurredAt) : IDomainEvent;
