using Folio.Domain.Common;

namespace Folio.Domain.Visits;

/// <summary>
/// One visit to one portfolio: the path through it, what was done along the way, and a score.
///
/// <para><b>Privacy is the invariant, not a feature.</b> SPEC 4.1 lists what is collected and,
/// more usefully, what is not: no IP, no fingerprint, no recording, no cookie. So this aggregate
/// has no field an address could be written into, the session id is a random string the browser
/// keeps in <c>sessionStorage</c> and forgets with the tab, the country is two letters the edge
/// already knew, the referrer is a host, and the device and viewport are buckets. A reader of
/// the table learns how the site is used and not by whom.</para>
///
/// <para>Bounded on both lists. A session that could grow forever is a way to fill a disk from a
/// single open tab, and nothing the dashboard shows needs the two-hundred-and-first page.</para>
/// </summary>
public sealed class VisitSession : AggregateRoot<VisitSessionId>
{
#pragma warning disable CS8618 // EF Core materialization
    private VisitSession() { }
#pragma warning restore CS8618

    public const int MaxSessionIdLength = 64;
    public const int MaxPageVisits = 200;
    public const int MaxEvents = 500;

    private readonly List<PageVisit> _path = new();
    private readonly List<InteractionEvent> _events = new();

    private VisitSession(
        VisitSessionId id, PortfolioId portfolioId, string sessionId, DateTimeOffset startedAt,
        string? country, DeviceClass device, ViewportBucket viewport, ConnectionType? connection,
        string? referrerHost, UtmParams? utm, bool isReturning)
        : base(id)
    {
        PortfolioId = portfolioId;
        SessionId = sessionId;
        StartedAt = startedAt;
        LastSeenAt = startedAt;
        Country = country;
        Device = device;
        Viewport = viewport;
        Connection = connection;
        ReferrerHost = referrerHost;
        Utm = utm;
        IsReturning = isReturning;
    }

    public PortfolioId PortfolioId { get; private set; }

    /// <summary>
    /// The browser's own random id for this tab. Not an identity: it is minted by the client,
    /// lives in <c>sessionStorage</c>, and nothing in the system can join it to a person.
    /// </summary>
    public string SessionId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>Two letters from the edge, or null. Never derived here from anything.</summary>
    public string? Country { get; private set; }

    public DeviceClass Device { get; private set; }
    public ViewportBucket Viewport { get; private set; }
    public ConnectionType? Connection { get; private set; }

    /// <summary>The referring site's host. The path and query it came with are not kept.</summary>
    public string? ReferrerHost { get; private set; }

    public UtmParams? Utm { get; private set; }

    /// <summary>
    /// Whether the browser said it had been here before. The browser knows that from its own
    /// storage; the server has no way to, and SPEC 4.4 says it must not try.
    /// </summary>
    public bool IsReturning { get; private set; }

    public IReadOnlyList<PageVisit> Path => _path;
    public IReadOnlyList<InteractionEvent> Events => _events;

    /// <summary>Every page's dwell, summed. Recomputed on each batch rather than trusted from the client.</summary>
    public int TotalDwellMs { get; private set; }

    /// <summary>SPEC 4.2's score, recomputed on every batch.</summary>
    public double Score { get; private set; }

    /// <summary>When the threshold was first crossed. Set once, which is what "once per session" means.</summary>
    public DateTimeOffset? HighIntentRaisedAt { get; private set; }

    public int CaseStudiesRead =>
        _events.Where(e => e.Kind == InteractionKind.WorkOpened && e.Subject is not null)
            .Select(e => e.Subject!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

    public bool CvDownloaded => _events.Any(e => e.Kind == InteractionKind.CvDownloaded);

    public bool ChatEngaged => _events.Any(e => e.Kind == InteractionKind.ChatStarted);

    /// <summary>The page the visitor was last on, which is what the alert names.</summary>
    public string? CurrentPath => _path.Count == 0 ? null : _path[^1].Path;

    public static Result<VisitSession> Start(
        PortfolioId portfolioId, string? sessionId, DateTimeOffset startedAt, string? country,
        DeviceClass device, ViewportBucket viewport, ConnectionType? connection,
        string? referrerHost, UtmParams? utm, bool isReturning)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            return Result<VisitSession>.Fail(new Error("visit.session_id", "A visit carries the browser's session id."));

        var id = sessionId.Trim();

        if (id.Length > MaxSessionIdLength)
            return Result<VisitSession>.Fail(new Error("visit.session_id_too_long",
                $"A session id is at most {MaxSessionIdLength} characters."));

        if (referrerHost is { Length: > Visits.ReferrerHost.MaxLength })
            return Result<VisitSession>.Fail(new Error("visit.referrer_too_long",
                $"A referrer host is at most {Visits.ReferrerHost.MaxLength} characters."));

        // Country is accepted only in the shape CountryCode produces. The parser is the
        // boundary; this is the invariant that keeps a later caller from bypassing it.
        if (country is not null && CountryCode.Parse(country) != country)
            return Result<VisitSession>.Fail(new Error("visit.country",
                "A country is two upper-case letters from the edge, or nothing."));

        return Result<VisitSession>.Ok(new VisitSession(
            VisitSessionId.New(), portfolioId, id, startedAt, country, device, viewport,
            connection, referrerHost, utm, isReturning));
    }

    /// <summary>
    /// Appends a batch, recomputes the score, and raises <see cref="HighIntentVisitor"/> the
    /// first time the threshold is crossed - and only the first time.
    ///
    /// <para>A batch that would overflow either list is refused whole rather than truncated: the
    /// client is told, and a client that keeps sending into a full session is a client with a
    /// bug, not a visitor with a long afternoon.</para>
    /// </summary>
    public Result Record(
        IReadOnlyList<PageVisit> pages, IReadOnlyList<InteractionEvent> events,
        EngagementWeights weights, double highIntentThreshold, IDateTimeProvider clock)
    {
        if (_path.Count + pages.Count > MaxPageVisits)
            return Result.Fail(new Error("visit.path_full",
                $"A session holds at most {MaxPageVisits} page visits."));

        if (_events.Count + events.Count > MaxEvents)
            return Result.Fail(new Error("visit.events_full",
                $"A session holds at most {MaxEvents} events."));

        _path.AddRange(pages);
        _events.AddRange(events);

        LastSeenAt = clock.UtcNow;
        TotalDwellMs = _path.Sum(p => p.DwellMs);
        Score = EngagementScore.Compute(weights, TotalDwellMs, CaseStudiesRead, CvDownloaded, IsReturning, ChatEngaged);

        if (HighIntentRaisedAt is null && Score >= highIntentThreshold)
        {
            HighIntentRaisedAt = clock.UtcNow;

            Raise(new HighIntentVisitor(
                PortfolioId, SessionId, Country, ReferrerHost,
                (int)Math.Round(TotalDwellMs / 60_000.0), CaseStudiesRead, CvDownloaded,
                CurrentPath, clock.UtcNow));
        }

        return Result.Ok();
    }
}
