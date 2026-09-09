using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Seo;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// A link that has stopped answering reaches the owner, once, after it has really stopped.
///
/// <para>Portfolios rot outwards and nothing about that rot touches this system: an itch.io page
/// comes down, a repository is made private, a company site is redirected. The owner finds out
/// when the studio they sent it to finds out.</para>
///
/// <para>Two properties matter more than the checking itself. It must not report a single blip -
/// a 500 is somebody restarting a server, and a notification that cries wolf is a channel that
/// gets muted. And it must report once per stretch of being dead, not once per night, for the
/// same reason.</para>
/// </summary>
public static class LinkRotTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Link rot / a dead link is reported once, and not before it is dead");

        var dead = "https://example.invalid/gone";
        var alive = "https://example.invalid/fine";

        await using (var db = harness.NewContext())
        {
            var portfolio = await db.Portfolios.FirstAsync(p => p.Id == portfolioId);
            var contact = ContactInfo.Create(
                portfolio.Contact.Email,
                links: new[]
                {
                    SocialLink.Create(SocialKind.GitHub, WebUrl.Create(dead).Value, "code").Value,
                    SocialLink.Create(SocialKind.Website, WebUrl.Create(alive).Value, "site").Value,
                });

            Check.True(contact.IsSuccess, "the fixture portfolio cites two links");
            portfolio.UpdateContact(contact.Value, clock);
            await db.SaveChangesAsync();
        }

        var probe = new Answers(dead);

        // Two failures is below the threshold. A single bad night must not reach anybody: the
        // notification that cries wolf is the one that gets muted, and a muted channel loses
        // whatever it carries next.
        await Sweep(harness, clock, probe);
        await Sweep(harness, clock, probe);

        Check.True(await Reported(harness, portfolioId) == 0,
            $"two failures in a row tell nobody (threshold is {LinkCheck.FailuresBeforeReporting})");

        var state = await State(harness, dead);
        Check.True(state?.ConsecutiveFailures == 2,
            $"but they are counted ({state?.ConsecutiveFailures})");

        await Sweep(harness, clock, probe);

        Check.True(await Reported(harness, portfolioId) == 1,
            "the third does, and names it once");

        // And not again the next night, which is the difference between a useful notification and
        // one the owner turns off.
        await Sweep(harness, clock, probe);
        await Sweep(harness, clock, probe);

        Check.True(await Reported(harness, portfolioId) == 1,
            "and every night after that says nothing new");

        // The link that answered throughout is never mentioned, so this is not simply reporting
        // everything it was given.
        var healthy = await State(harness, alive);
        Check.True(healthy is { ConsecutiveFailures: 0, ReportedAt: null },
            "while the link that answered is not reported at all");

        // Back from the dead. The owner is told again if it dies again, because the second outage
        // is news even though the first was reported.
        probe.Recovered = true;
        await Sweep(harness, clock, probe);

        var recovered = await State(harness, dead);
        Check.True(recovered is { ConsecutiveFailures: 0, ReportedAt: null },
            "a link that comes back forgets it was ever reported");

        probe.Recovered = false;
        await Sweep(harness, clock, probe);
        await Sweep(harness, clock, probe);
        await Sweep(harness, clock, probe);

        Check.True(await Reported(harness, portfolioId) == 2,
            "so a second outage is reported as well, rather than swallowed by the first");
    }

    /// <summary>
    /// A portfolio past the end of one batch is still reached.
    ///
    /// <para>Ordered by id, it was not - and not rarely, never. The outbox and the scheduled
    /// publisher can take "the first N by id" because their batches drain: a message is marked
    /// processed, a due item is published, so the next pass sees different rows. Nothing here
    /// drains. A portfolio is checked and remains exactly as eligible as it was, so the same
    /// first N are taken every sweep and the N+1th is never checked for as long as the system
    /// runs.</para>
    ///
    /// <para>Asserted with a batch of one, because a batch of twenty would need twenty-one
    /// portfolios to show the same thing and would prove it no better.</para>
    /// </summary>
    public static async Task Rotates(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Link rot / the sweep reaches past the first batch");

        var first = "https://example.invalid/first";
        var second = "https://example.invalid/second";

        PortfolioId a, b;

        await using (var db = harness.NewContext())
        {
            a = await Publish(db, clock, "rotates-a", first);
            b = await Publish(db, clock, "rotates-b", second);
            await db.SaveChangesAsync();
        }

        var probe = new Answers("nothing-is-dead");
        var options = new LinkRotOptions { Pause = TimeSpan.Zero };

        await SweepWith(harness, clock, probe, options);

        var checkedFirst = await State(harness, first);
        var checkedSecond = await State(harness, second);

        Check.True(checkedFirst?.LastCheckedAt is not null,
            "a sweep checks the first portfolio");

        Check.True(checkedSecond?.LastCheckedAt is not null,
            checkedSecond?.LastCheckedAt is not null
                ? "and the second one in the same pass, rather than leaving it for a later batch "
                  + "that never comes"
                : "the second portfolio was never checked");

        // Every published portfolio, not a sample of them - asserted by comparing what the probe
        // was actually asked about against every link the published portfolios cite.
        //
        // The first version of this checked only that two named portfolios were reached, and a
        // batch of four out of five passed it: those two happened to sort early, so the test was
        // measuring the order GUIDs came out in rather than the rule. The rule is "all of them",
        // so all of them is what is counted.
        List<string> expected;

        await using (var db = harness.NewContext())
        {
            expected = new List<string>();

            foreach (var p in await db.Portfolios
                .Where(x => x.State == PublicationState.Published).ToListAsync())
            {
                var items = await db.WorkItems
                    .Where(w => w.PortfolioId == p.Id && w.State == PublicationState.Published)
                    .ToListAsync();

                expected.AddRange(CitedLinks.Of(p, items).Select(l => l.Url));
            }
        }

        Check.True(expected.Count >= 2,
            $"the published portfolios cite {expected.Count} link(s) between them");

        var missed = expected.Where(u => !probe.Seen.Contains(u, StringComparer.OrdinalIgnoreCase))
            .ToList();

        Check.True(missed.Count == 0,
            missed.Count == 0
                ? $"and one sweep asked about every one of them ({probe.Seen.Count} probed)"
                : $"these cited links were never probed, so the portfolios holding them are "
                  + $"invisible to the checker: {string.Join(", ", missed)}");

        // And the next sweep checks them again, rather than treating a checked portfolio as done.
        clock.Advance(TimeSpan.FromHours(1));
        await SweepWith(harness, clock, probe, options);

        var revisited = await State(harness, first);
        Check.True(revisited?.LastCheckedAt > checkedFirst?.LastCheckedAt,
            revisited?.LastCheckedAt > checkedFirst?.LastCheckedAt
                ? "and the next sweep checks them all again, so a link that dies later is found"
                : "the first portfolio was not re-checked, so rot after the first sweep is never "
                  + "noticed");
    }

    private static async Task<PortfolioId> Publish(
        FolioDbContext db, FixedClock clock, string slug, string url)
    {
        var portfolio = Portfolio.Create(
            UserId.New(), Slug.Create(slug).Value,
            Profile.Create("Owner", "Headline").Value,
            ContactInfo.Create(
                EmailAddress.Create($"{slug}@example.com").Value,
                links: new[]
                {
                    SocialLink.Create(SocialKind.Website, WebUrl.Create(url).Value, "site").Value,
                }).Value).Value;

        portfolio.Publish(clock);
        db.Portfolios.Add(portfolio);
        return portfolio.Id;
    }

    private static async Task SweepWith(
        SqliteHarness harness, FixedClock clock, ILinkProbe probe, LinkRotOptions options)
    {
        await using var db = harness.NewContext();

        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton<IDateTimeProvider>(clock);
        services.AddSingleton(probe);

        var checker = new LinkRotChecker(
            new OneScope(services.BuildServiceProvider()),
            Options.Create(options),
            NullLogger<LinkRotChecker>.Instance);

        await checker.Sweep(options, default);
    }

    private static async Task Sweep(SqliteHarness harness, FixedClock clock, ILinkProbe probe)
    {
        await using var db = harness.NewContext();

        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton<IDateTimeProvider>(clock);
        services.AddSingleton(probe);

        var checker = new LinkRotChecker(
            new OneScope(services.BuildServiceProvider()),
            Options.Create(new LinkRotOptions { Pause = TimeSpan.Zero }),
            NullLogger<LinkRotChecker>.Instance);

        await checker.Sweep(new LinkRotOptions { Pause = TimeSpan.Zero }, default);
    }

    /// <summary>How many times the owner has been told, counted off the outbox because that is
    /// where a raised event actually goes.</summary>
    private static async Task<int> Reported(SqliteHarness harness, PortfolioId portfolioId)
    {
        await using var db = harness.NewContext();
        return await db.Outbox.CountAsync(m => m.Type == nameof(LinkRotted));
    }

    private static async Task<LinkCheck?> State(SqliteHarness harness, string url)
    {
        await using var db = harness.NewContext();
        var hash = LinkCheck.HashOf(url);
        return await db.LinkChecks.FirstOrDefaultAsync(c => c.UrlHash == hash);
    }

    /// <summary>Answers 404 for one address and 200 for everything else, until it recovers.</summary>
    private sealed class Answers : ILinkProbe
    {
        private readonly string _dead;

        public Answers(string dead) => _dead = dead;

        public bool Recovered { get; set; }

        /// <summary>Every address this was asked about, so a test can assert what the sweep
        /// covered rather than what it happened to reach first.</summary>
        public List<string> Seen { get; } = new();

        public Task<LinkProbeResult> Probe(string url, CancellationToken ct)
        {
            Seen.Add(url);

            return Task.FromResult(
                !Recovered && string.Equals(url, _dead, StringComparison.OrdinalIgnoreCase)
                    ? new LinkProbeResult(404, false, "Not Found")
                    : new LinkProbeResult(200, true));
        }
    }

    private sealed class OneScope : IServiceScopeFactory, IServiceScope
    {
        public OneScope(IServiceProvider provider) => ServiceProvider = provider;

        public IServiceProvider ServiceProvider { get; }

        public IServiceScope CreateScope() => this;

        public void Dispose() { }
    }
}
