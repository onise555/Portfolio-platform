using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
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

        public Task<LinkProbeResult> Probe(string url, CancellationToken ct) =>
            Task.FromResult(!Recovered && string.Equals(url, _dead, StringComparison.OrdinalIgnoreCase)
                ? new LinkProbeResult(404, false, "Not Found")
                : new LinkProbeResult(200, true));
    }

    private sealed class OneScope : IServiceScopeFactory, IServiceScope
    {
        public OneScope(IServiceProvider provider) => ServiceProvider = provider;

        public IServiceProvider ServiceProvider { get; }

        public IServiceScope CreateScope() => this;

        public void Dispose() { }
    }
}
