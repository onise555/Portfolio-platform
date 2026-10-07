using Folio.Application.Contracts;
using Folio.Application.Visits;
using Folio.Domain.Common;
using Folio.Domain.Visits;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// SPEC 4 through the use cases: a batch lands on the right session, the headers are reduced to
/// what may be kept, the dashboard reads from rollups, and a stranger reads nothing.
/// </summary>
public static class VisitUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId, string slug)
    {
        Check.Section("Visits / a batch is recorded for the browser's session");

        var record = new RecordVisitBatchHandler(w.Portfolios, w.Visits, w.Engagement, w.Pulses, w.Uow, w.Clock);

        var first = await record.Handle(Batch(slug, "tab-1",
            pages: new[] { new PageVisitDto("/", 30_000, 100), new PageVisitDto("/work/ledger", 90_000, 80) },
            events: new[] { new InteractionEventDto("WorkOpened", "ledger") }), default);

        Check.Ok(first, "the first batch from a tab starts its session");
        Check.True(w.Visits.Items.Count == 1, "one session exists");

        var session = w.Visits.Items[0];
        Check.True(session.SessionId == "tab-1" && session.Path.Count == 2 && session.Events.Count == 1,
            "with the pages and the event the batch carried");
        Check.True(session.Country == "GE", "the country header's two letters are kept, upper-cased");
        Check.True(session.ReferrerHost == "www.linkedin.com", "the referrer is reduced to its host");
        Check.True(session.Device == DeviceClass.Desktop && session.Viewport == ViewportBucket.Wide
                   && session.Connection == ConnectionType.Fast,
            "the device is a class, the viewport a bucket, the connection a step");

        var second = await record.Handle(Batch(slug, "tab-1",
            pages: new[] { new PageVisitDto("/method", 60_000, 50) },
            events: Array.Empty<InteractionEventDto>()), default);

        Check.Ok(second, "a second batch from the same tab");
        Check.True(w.Visits.Items.Count == 1 && session.Path.Count == 3,
            "lands on the same session rather than starting another");

        Check.True(w.Pulses.Published.Count == 2, $"every batch told the live stream ({w.Pulses.Published.Count})");
        var pulse = w.Pulses.Published[^1];
        Check.True(pulse.PortfolioId == portfolioId && pulse.Path == "/method" && pulse.Country == "GE"
                   && pulse.Device == "Desktop" && Check.Near(pulse.Score, session.Score),
            "and a pulse is the path, the country, the device and the score - nothing else");

        Check.Section("Visits / what the headers may and may not contribute");

        // The clock moves between tabs so "most recent" has an order to be asserted against.
        w.Clock.Advance(TimeSpan.FromMinutes(1));

        var masked = await record.Handle(Batch(slug, "tab-2", country: "203.0.113.9", referer: "not a url"), default);
        Check.Ok(masked, "a batch whose edge headers are rubbish is still recorded");
        var anonymous = w.Visits.Items.Single(s => s.SessionId == "tab-2");
        Check.True(anonymous.Country is null && anonymous.ReferrerHost is null,
            "with no country and no referrer, rather than an address in either column");

        Check.Section("Visits / what a batch may not say");

        Check.Fails(await record.Handle(Batch("no-such-portfolio", "tab-3"), default),
            "portfolio.not_found", "a batch for a portfolio that does not exist");
        Check.Fails(await record.Handle(Batch(slug, "tab-3", device: "Toaster"), default),
            "visit.device", "an unknown device class");
        Check.Fails(await record.Handle(Batch(slug, "tab-3", connection: "dial-up"), default),
            "visit.connection", "an unknown connection step");
        Check.Fails(await record.Handle(Batch(slug, "tab-3",
                events: new[] { new InteractionEventDto("Sneezed") }), default),
            "visit.event_kind", "an event kind the domain does not list");
        Check.Fails(await record.Handle(Batch(slug, "tab-3",
                pages: new[] { new PageVisitDto("work", 1, 1) }), default),
            "visit.path", "a page that is not a site-relative path");
        Check.Fails(await record.Handle(Batch(slug, "   "), default),
            "visit.session_id", "and a blank session id, which is no session at all");
        Check.True(w.Visits.Items.Count == 2, "none of which created a session");

        Check.Section("Visits / the threshold is configuration, and crossing it is announced once");

        w.Engagement.HighIntentThreshold = 2;
        w.Clock.Advance(TimeSpan.FromMinutes(1));

        var keen = await record.Handle(Batch(slug, "tab-4",
            pages: new[] { new PageVisitDto("/work/signal-loss", 3 * 60_000, 100) }), default);
        Check.Ok(keen, "three minutes against a threshold of two");

        var keenSession = w.Visits.Items.Single(s => s.SessionId == "tab-4");
        Check.True(keenSession.DomainEvents.OfType<HighIntentVisitor>().Count() == 1,
            "raised HighIntentVisitor for the outbox to carry");
        Check.True(w.Pulses.Published[^1].HighIntent, "and the pulse says so");

        w.Engagement.HighIntentThreshold = EngagementWeights.DefaultHighIntentThreshold;

        Check.Section("Visits / the owner's reads");

        var today = DateOnly.FromDateTime(w.Clock.UtcNow.UtcDateTime);
        w.Rollups.Items.Add(VisitDailyRollup.Build(new PortfolioId(portfolioId), today, w.Visits.Items, w.Clock.UtcNow));
        w.Rollups.Items.Add(VisitDailyRollup.Build(new PortfolioId(portfolioId), today.AddDays(-40), Array.Empty<VisitSession>(), w.Clock.UtcNow));

        var summary = new GetVisitSummaryHandler(w.Portfolios, w.Rollups, w.Clock);

        var month = await summary.Handle(new GetVisitSummaryQuery(owner, portfolioId, null), default);
        Check.Ok(month, "the owner asks for the default window");
        Check.True(month.Value.Days == 30 && month.Value.To == today && month.Value.From == today.AddDays(-29),
            "which is the last thirty days, today included");
        Check.True(month.Value.Series.Count == 1 && month.Value.Visits == 5 && month.Value.UniqueSessions == 3,
            $"and sums the rollups inside it: {month.Value.Visits} visits over {month.Value.UniqueSessions} sessions");
        Check.True(month.Value.TopPages.Any(p => p.Key == "/" && p.Count == 2), "with the top pages merged");
        Check.True(month.Value.Countries.SequenceEqual(new[] { new RollupEntryDto("GE", 2) }),
            "and the countries - two sessions had one, one had none");

        var year = await summary.Handle(new GetVisitSummaryQuery(owner, portfolioId, 400), default);
        Check.True(year.Value.Days == 365 && year.Value.Series.Count == 2,
            "a window is at most a year, and a wider one reaches the older rollup");

        Check.Fails(await summary.Handle(new GetVisitSummaryQuery(Guid.NewGuid(), portfolioId, 30), default),
            "portfolio.forbidden", "a stranger is refused the summary");

        var recent = new ListRecentVisitSessionsHandler(w.Portfolios, w.Visits);
        var sessions = await recent.Handle(new ListRecentVisitSessionsQuery(owner, portfolioId, 2), default);
        Check.Ok(sessions, "the owner lists recent sessions");
        Check.True(sessions.Value.Count == 2 && sessions.Value[0].SessionId == "tab-4",
            "newest first, as many as asked for");
        Check.True(sessions.Value.All(s => s.Country is null || s.Country.Length == 2),
            "and nothing in a row is longer than a country code or wider than a bucket");

        Check.Fails(await recent.Handle(new ListRecentVisitSessionsQuery(Guid.NewGuid(), portfolioId, null), default),
            "portfolio.forbidden", "a stranger is refused the sessions");

        var stream = new OpenVisitStreamHandler(w.Portfolios);
        Check.Ok(await stream.Handle(new OpenVisitStreamQuery(owner, portfolioId), default), "the owner may open the live stream");
        Check.Fails(await stream.Handle(new OpenVisitStreamQuery(Guid.NewGuid(), portfolioId), default),
            "portfolio.forbidden", "a stranger may not");
    }

    private static RecordVisitBatchCommand Batch(
        string slug, string sessionId,
        IReadOnlyList<PageVisitDto>? pages = null, IReadOnlyList<InteractionEventDto>? events = null,
        string device = "Desktop", string? connection = "Fast",
        string? referer = "https://www.linkedin.com/in/somebody", string? country = "ge") =>
        new(slug, sessionId, new DateTimeOffset(2026, 7, 26, 11, 0, 0, TimeSpan.Zero),
            device, 1280, connection, referer, country, null, null, null, false,
            pages ?? new[] { new PageVisitDto("/", 1_000, 10) }, events ?? Array.Empty<InteractionEventDto>());
}
