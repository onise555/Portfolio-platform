using Folio.Domain.Common;
using Folio.Domain.Visits;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// SPEC 4: what a visit may carry, how it is scored, and that the alert fires once.
///
/// <para>The privacy rule is asserted as refusals and absences: the country is accepted only in
/// the two-letter shape the edge produces, the referrer survives only as a host, and the
/// aggregate has nowhere to put anything else. The score is asserted against the sentence in
/// SPEC 4.2 - eight minutes, three case studies, the CV - because that is the visitor it was
/// written for.</para>
/// </summary>
public static class VisitSessionTests
{
    public static void Run()
    {
        Check.Section("Visits / what one page visit may say");

        var at = new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero);

        Check.Fails(PageVisit.Create("work/ledger", 1000, 50, at), "visit.path", "a path is site-relative, so it starts with a slash");
        Check.Fails(PageVisit.Create("", 1000, 50, at), "visit.path", "and it is not blank");
        Check.Fails(PageVisit.Create("/" + new string('a', PageVisit.MaxPathLength), 1000, 50, at),
            "visit.path_too_long", "and not longer than a path can be");
        Check.Fails(PageVisit.Create("/work", -1, 50, at), "visit.dwell_negative", "dwell cannot be negative");
        Check.Fails(PageVisit.Create("/work", 1000, 101, at), "visit.scroll_range", "scroll depth is a percentage");
        Check.Fails(PageVisit.Create("/work", 1000, -1, at), "visit.scroll_range", "in both directions");

        var page = PageVisit.Create("/work/ledger?utm_source=x#top", 5_000, 80, at).Value;
        Check.True(page.Path == "/work/ledger", "the query string and fragment are not kept - they are where tokens and search terms live");
        Check.True(PageVisit.Create("/s/4MIf4nX1DOQtk0y8LVXkrc", 5_000, 80, at).Value.Path == PageVisit.SharedLinkPage,
            "a shared link's token is in its path, and a visit keeps the page as /s - the token is the link");
        Check.True(PageVisit.Create("/s", 5_000, 80, at).Value.Path == "/s" && PageVisit.Create("/sitemap", 5_000, 80, at).Value.Path == "/sitemap"
                   && PageVisit.Create("/work/s/plain", 5_000, 80, at).Value.Path == "/work/s/plain",
            "and only a shared link's: /s itself, /sitemap and a deeper /s/ are left as they are");
        Check.True(PageVisit.Create("/work", int.MaxValue, 0, at).Value.DwellMs == PageVisit.MaxDwellMs,
            "a dwell longer than a day is a tab left open, and is capped at a day");

        Check.Section("Visits / what one event may say");

        Check.Fails(InteractionEvent.Create(InteractionKind.WorkOpened, new string('s', InteractionEvent.MaxSubjectLength + 1), null, at),
            "visit.subject_too_long", "a subject is bounded");
        Check.Fails(InteractionEvent.Create(InteractionKind.VideoProgress, "trailer", -5, at),
            "visit.value_negative", "a value cannot be negative");
        Check.True(InteractionEvent.Create(InteractionKind.WorkOpened, "  ledger  ", null, at).Value.Subject == "ledger",
            "a subject is trimmed");
        Check.True(InteractionEvent.Create(InteractionKind.CvDownloaded, "   ", null, at).Value.Subject is null,
            "and a blank one is nothing rather than three spaces");

        Check.Section("Visits / campaign parameters");

        Check.True(UtmParams.Create(null, "  ", null).Value is null, "no UTM at all is null, not an empty record");
        Check.Fails(UtmParams.Create(new string('u', UtmParams.MaxLength + 1), null, null),
            "visit.utm_too_long", "a UTM parameter is a label, not a channel for a whole URL");
        var utm = UtmParams.Create(" linkedin ", "social", null).Value!;
        Check.True(utm.Source == "linkedin" && utm.Medium == "social" && utm.Campaign is null, "and the ones given are kept, trimmed");

        Check.Section("Visits / the country is two letters from the edge, and nothing else");

        Check.True(CountryCode.Parse("DE") == "DE", "two letters pass");
        Check.True(CountryCode.Parse("ge") == "GE", "in either case");
        Check.True(CountryCode.Parse("XX") is null, "Cloudflare's 'unknown' is unknown");
        Check.True(CountryCode.Parse("T1") is null, "and so is the Tor marker - it would single out the people who asked not to be");
        Check.True(CountryCode.Parse("Germany") is null, "a name is not a code");
        Check.True(CountryCode.Parse("203.0.113.9") is null, "and an address is certainly not one");
        Check.True(CountryCode.Parse(null) is null && CountryCode.Parse("") is null, "absent is null");

        Check.Section("Visits / the referrer survives as a host");

        Check.True(ReferrerHost.FromReferer("https://www.LinkedIn.com/in/somebody?trk=abc") == "www.linkedin.com",
            "the path and query - the profile, the tracking id - are dropped; the host is kept, lower-cased");
        Check.True(ReferrerHost.FromReferer("") is null && ReferrerHost.FromReferer(null) is null, "no referrer is null");
        Check.True(ReferrerHost.FromReferer("not a url") is null, "and so is something that is not an address");
        Check.True(ReferrerHost.FromReferer("ftp://files.example") is null, "only http and https count");

        Check.Section("Visits / the viewport is a bucket");

        Check.True(Viewport.Bucket(320) == ViewportBucket.Compact
                   && Viewport.Bucket(800) == ViewportBucket.Medium
                   && Viewport.Bucket(1200) == ViewportBucket.Wide
                   && Viewport.Bucket(1920) == ViewportBucket.Ultrawide,
            "four buckets, so a width cannot be one of the numbers a fingerprint is built from");

        Check.Section("Visits / starting a session");

        var portfolio = PortfolioId.New();

        Check.Fails(Start(portfolio, sessionId: " "), "visit.session_id", "a session carries the browser's id");
        Check.Fails(Start(portfolio, sessionId: new string('s', VisitSession.MaxSessionIdLength + 1)),
            "visit.session_id_too_long", "and it is bounded");
        Check.Fails(Start(portfolio, country: "Germany"), "visit.country", "a country that is not two upper-case letters is refused at the aggregate too");
        Check.Fails(Start(portfolio, referrer: new string('h', ReferrerHost.MaxLength + 1)),
            "visit.referrer_too_long", "and a referrer longer than a host can be");

        var session = Start(portfolio).Value;
        Check.True(session.SessionId == "tab-1" && session.Country == "DE" && session.ReferrerHost == "www.linkedin.com",
            "a valid session keeps what it was given");
        Check.True(session.Path.Count == 0 && session.Events.Count == 0 && session.Score == 0,
            "and starts empty, unscored");
        Check.True(session.LastSeenAt == session.StartedAt, "last seen is the start until a batch arrives");

        Check.Section("Visits / a batch is appended and the score recomputed");

        var clock = new FixedClock { UtcNow = at.AddMinutes(1) };
        var weights = EngagementWeights.Default;
        const double threshold = EngagementWeights.DefaultHighIntentThreshold;

        Check.Ok(session.Record(
                new[] { Page("/", 60_000), Page("/work", 60_000) },
                Array.Empty<InteractionEvent>(), weights, threshold, clock),
            "two minutes across two pages");

        Check.True(session.Path.Count == 2 && session.TotalDwellMs == 120_000, "the pages are kept and the dwell summed");
        Check.True(Check.Near(session.Score, 2.0), $"two minutes at the default weight scores 2 (got {session.Score})");
        Check.True(session.LastSeenAt == clock.UtcNow, "and last seen moves to now");
        Check.True(session.CurrentPath == "/work", "the current page is the last one read");
        Check.True(session.DomainEvents.Count == 0, "two minutes is a recruiter, not a signal");

        Check.Section("Visits / SPEC 4.2's visitor crosses the threshold, once");

        // Eight minutes, three case studies, the CV: 8 + 9 + 10 = 27, over the default of 20.
        var keen = Start(portfolio, sessionId: "tab-2").Value;

        Check.Ok(keen.Record(
                new[] { Page("/work/ledger", 4 * 60_000), Page("/work/signal-loss", 4 * 60_000) },
                new[]
                {
                    Event(InteractionKind.WorkOpened, "ledger"),
                    Event(InteractionKind.WorkOpened, "signal-loss"),
                    Event(InteractionKind.WorkOpened, "ledger"),
                    Event(InteractionKind.WorkOpened, "subtitle-translator"),
                    Event(InteractionKind.CvDownloaded, null),
                },
                weights, threshold, clock),
            "eight minutes, three case studies (one opened twice), the CV");

        Check.True(keen.CaseStudiesRead == 3, $"a case study opened twice is read once ({keen.CaseStudiesRead})");
        Check.True(keen.CvDownloaded, "the CV download is seen");
        Check.True(Check.Near(keen.Score, 27.0), $"8·1 + 3·3 + 10 = 27 ({keen.Score})");
        Check.True(keen.HighIntentRaisedAt == clock.UtcNow, "the threshold was crossed and the moment recorded");

        var raised = keen.DomainEvents.OfType<HighIntentVisitor>().ToList();
        Check.True(raised.Count == 1, $"HighIntentVisitor was raised exactly once ({raised.Count})");

        var e = raised[0];
        Check.True(e.PortfolioId == portfolio && e.SessionId == "tab-2" && e.Country == "DE"
                   && e.ReferrerHost == "www.linkedin.com" && e.Minutes == 8 && e.CaseStudiesRead == 3
                   && e.CvDownloaded && e.CurrentPath == "/work/signal-loss",
            "and carries everything the notification sentence needs");

        var firstRaise = keen.HighIntentRaisedAt;
        clock.Advance(TimeSpan.FromMinutes(5));

        Check.Ok(keen.Record(new[] { Page("/method", 5 * 60_000) }, Array.Empty<InteractionEvent>(), weights, threshold, clock),
            "five more minutes arrive");

        Check.True(Check.Near(keen.Score, 32.0), $"the score keeps climbing ({keen.Score})");
        Check.True(keen.DomainEvents.OfType<HighIntentVisitor>().Count() == 1,
            "but crossing the threshold is a thing that happens once per session");
        Check.True(keen.HighIntentRaisedAt == firstRaise, "and the moment it happened does not move");

        Check.Section("Visits / the other two terms of the formula");

        var returning = Start(portfolio, sessionId: "tab-3", returning: true).Value;
        Check.Ok(returning.Record(
                new[] { Page("/", 60_000) }, new[] { Event(InteractionKind.ChatStarted, null) },
                weights, threshold, clock),
            "a returning visitor who talks to the assistant for a minute");
        Check.True(Check.Near(returning.Score, 1 + 5 + 4), $"1 min + repeat (5) + chat (4) = 10 ({returning.Score})");

        var custom = new EngagementWeights(Dwell: 0, CaseStudiesRead: 0, CvDownload: 0, RepeatVisit: 0, ChatEngaged: 50);
        var weighted = Start(portfolio, sessionId: "tab-4").Value;
        Check.Ok(weighted.Record(Array.Empty<PageVisit>(), new[] { Event(InteractionKind.ChatStarted, null) }, custom, 40, clock),
            "weights come from outside the aggregate");
        Check.True(Check.Near(weighted.Score, 50) && weighted.HighIntentRaisedAt is not null,
            "so a deployment that values chat alone can make chat alone the signal");

        Check.Section("Visits / both lists are bounded");

        var full = Start(portfolio, sessionId: "tab-5").Value;
        var manyPages = Enumerable.Range(0, VisitSession.MaxPageVisits).Select(i => Page($"/p/{i}", 1)).ToList();
        Check.Ok(full.Record(manyPages, Array.Empty<InteractionEvent>(), weights, threshold, clock), "two hundred pages fit");
        Check.Fails(full.Record(new[] { Page("/one-more", 1) }, Array.Empty<InteractionEvent>(), weights, threshold, clock),
            "visit.path_full", "the two hundred and first does not");

        var manyEvents = Enumerable.Range(0, VisitSession.MaxEvents + 1)
            .Select(_ => Event(InteractionKind.BlockRead, "b")).ToList();
        Check.Fails(full.Record(Array.Empty<PageVisit>(), manyEvents, weights, threshold, clock),
            "visit.events_full", "and five hundred and one events are refused whole rather than truncated");

        Check.Section("Visits / a day's rollup is arithmetic over sessions");

        var day = new DateOnly(2026, 9, 1);
        var midnight = new DateTimeOffset(2026, 9, 1, 23, 50, 0, TimeSpan.Zero);
        var rollupClock = new FixedClock { UtcNow = midnight };

        var a = Start(portfolio, sessionId: "a", country: "DE", referrer: "https://www.linkedin.com/").Value;
        a.Record(new[] { Page("/", 10_000, at), Page("/work/ledger", 30_000, at.AddMinutes(1)) },
            new[] { Event(InteractionKind.CvDownloaded, null, at.AddMinutes(2)) }, weights, threshold, rollupClock);

        var b = Start(portfolio, sessionId: "b", country: "GE", referrer: "https://t.co/x").Value;
        b.Record(new[] { Page("/work/ledger", 20_000, at.AddHours(2)) }, Array.Empty<InteractionEvent>(), weights, threshold, rollupClock);

        // Spans midnight: one page today, one tomorrow. Each counts on its own day.
        var c = Start(portfolio, sessionId: "c", country: "DE", referrer: null).Value;
        c.Record(new[] { Page("/", 40_000, midnight), Page("/method", 40_000, midnight.AddMinutes(20)) },
            new[] { Event(InteractionKind.CvDownloaded, null, midnight.AddMinutes(20)) }, weights, threshold, rollupClock);

        var rollup = VisitDailyRollup.Build(portfolio, day, new[] { a, b, c }, rollupClock.UtcNow);

        Check.True(rollup.Visits == 4, $"four page visits fell on the day ({rollup.Visits})");
        Check.True(rollup.UniqueSessions == 3, $"from three sessions ({rollup.UniqueSessions})");
        Check.True(rollup.AvgDwellMs == 25_000, $"the average dwell is of the day's pages: (10+30+20+40)/4 s ({rollup.AvgDwellMs})");
        Check.True(rollup.TopPages.Count == 2 && rollup.TopPages[0] == new RollupEntry("/", 2)
                   && rollup.TopPages[1] == new RollupEntry("/work/ledger", 2),
            "top pages are counted and ordered, ties by name");
        Check.True(rollup.TopReferrers.SequenceEqual(new[] { new RollupEntry("t.co", 1), new RollupEntry("www.linkedin.com", 1) }),
            "referrers are hosts, one per session, and a session with none is not a referrer");
        Check.True(rollup.Countries.SequenceEqual(new[] { new RollupEntry("DE", 2), new RollupEntry("GE", 1) }),
            "countries are counted per session");
        Check.True(rollup.CvDownloads == 1, $"one CV download happened on the day; the other was after midnight ({rollup.CvDownloads})");

        var tomorrow = VisitDailyRollup.Build(portfolio, day.AddDays(1), new[] { a, b, c }, rollupClock.UtcNow);
        Check.True(tomorrow.Visits == 1 && tomorrow.UniqueSessions == 1 && tomorrow.CvDownloads == 1 && tomorrow.AvgDwellMs == 40_000,
            "and the page after midnight is tomorrow's, with its CV download");

        var id = rollup.Id;
        rollup.Refresh(new[] { a }, rollupClock.UtcNow.AddHours(1));
        Check.True(rollup.Id == id && rollup.Visits == 2 && rollup.UniqueSessions == 1,
            "refreshing recomputes in place and keeps the row's identity");
    }

    private static Result<VisitSession> Start(
        PortfolioId portfolio, string sessionId = "tab-1", string? country = "DE",
        string? referrer = "https://www.linkedin.com/in/somebody", bool returning = false) =>
        VisitSession.Start(
            portfolio, sessionId, new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero),
            country, DeviceClass.Desktop, ViewportBucket.Wide, ConnectionType.Fast,
            referrer is null ? null : ReferrerHost.FromReferer(referrer) ?? referrer,
            null, returning);

    private static PageVisit Page(string path, int dwellMs, DateTimeOffset? at = null) =>
        PageVisit.Create(path, dwellMs, 100, at ?? new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero)).Value;

    private static InteractionEvent Event(InteractionKind kind, string? subject, DateTimeOffset? at = null) =>
        InteractionEvent.Create(kind, subject, null, at ?? new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero)).Value;
}
