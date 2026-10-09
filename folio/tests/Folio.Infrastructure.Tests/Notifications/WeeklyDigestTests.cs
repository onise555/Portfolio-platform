using Folio.Application.Abstractions;
using Folio.Domain.Assistant;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Portfolios;
using Folio.Domain.Users;
using Folio.Infrastructure.Assistant;
using Folio.Infrastructure.Copilot;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>SPEC 16.3: the week reaches the owner once, by the notice channel, in its own sentence.</summary>
public static class WeeklyDigestTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Copilot / the week is written once and read by the handler");

        var monday = new DateOnly(2026, 7, 27);
        var portfolioId = await Seed(harness, clock, monday);

        // The job: Monday after the hour writes it; a second pass, a restart, another instance
        // all find the row already there.
        clock.UtcNow = new DateTimeOffset(monday.Year, monday.Month, monday.Day, 9, 0, 0, TimeSpan.Zero);
        var job = Job(harness, clock, new CopilotOptions { DigestHourUtc = 7 });
        // Other suites leave published portfolios in this database; each gets its own row, once.
        var written = await job.RunOnce(default);
        Check.True(written >= 1, $"on Monday after the hour, one digest is due per published portfolio ({written})");
        Check.True(await job.RunOnce(default) == 0, "a second pass the same week writes nothing");
        Check.True(await Job(harness, clock, new CopilotOptions { DigestHourUtc = 7 }).RunOnce(default) == 0, "and so does another instance");
        clock.UtcNow = clock.UtcNow.AddDays(1);
        Check.True(await job.RunOnce(default) == 0, "Tuesday is not the day");
        clock.UtcNow = new DateTimeOffset(monday.Year, monday.Month, monday.Day, 6, 0, 0, TimeSpan.Zero);
        Check.True(await job.RunOnce(default) == 0, "and Monday before the hour is not the time");

        await using (var db = harness.NewContext())
        {
            var expected = WeeklyDigestJob.MessageIdFor(portfolioId, monday.AddDays(-7));
            var rows = await db.Outbox.Where(m => m.Type == nameof(WeeklyDigestDue) && m.MessageId == expected).ToListAsync();
            Check.True(rows.Count == 1 && rows[0].Payload.Contains(portfolioId.Value.ToString(), StringComparison.OrdinalIgnoreCase),
                "one row for this portfolio, with the id the portfolio and the week derive");
        }

        // The handler: the week before the Monday, against the week before that.
        var recorder = new Recorder();
        // Run under a Georgian culture on every machine: the English subject once came out
        // "20 ივლ to 26 ივლ" on a server set to Georgian, and an English CI runner never saw it.
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("ka-GE");
        await using (var db = harness.NewContext())
        {
            var handler = new WeeklyDigestNotificationHandler(db, new INotificationSender[] { recorder }, NullLogger<WeeklyDigestNotificationHandler>.Instance);
            await handler.Handle(new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(WeeklyDigestDue),
                Payload = JsonStore.WriteObject(new WeeklyDigestDue(portfolioId, monday.AddDays(-7), clock.UtcNow)),
                OccurredAt = clock.UtcNow,
            }, default);
        }
        System.Globalization.CultureInfo.CurrentCulture = culture;
        Check.True(recorder.Sent?.Subject == "Your week, 20 Jul to 26 Jul", $"the subject names the week ({recorder.Sent?.Subject})");
        Check.True(HighIntentVisitorNotificationTests.Sentence(recorder.Sent?.Body) == "340 visits, +40% on the week before; top source www.linkedin.com; top page /work/subtitle-translator; 3 CV downloads.",
            $"and the body is SPEC 16.3's sentence from the rollups ({recorder.Sent?.Body})");
        var weekLink = HighIntentVisitorNotificationTests.OpenLine(recorder.Sent?.Body);
        Check.True(weekLink is null || weekLink.EndsWith("/admin/visits", StringComparison.Ordinal),
            weekLink is null ? "and no link where the site's address is not known" : $"and the link under it opens the week ({weekLink})");

        Check.Section("Copilot / the owner's commands, in words");

        var slugs = new HashSet<string> { "subtitle-translator", "ledger", "lantern-run" };
        var link = Intents.ForOwner("Create a share link for TBC, subtitle-translator and ledger first, recruiter lens", slugs);
        Check.True(link is { Tool: AssistantToolNames.CreateShareLink } && link.Arguments.Contains("\"label\":\"TBC\"", StringComparison.Ordinal)
                   && link.Arguments.Contains("\"pieces\":[\"subtitle-translator\",\"ledger\"]", StringComparison.Ordinal) && link.Arguments.Contains("\"lens\":\"Recruiter\"", StringComparison.Ordinal),
            $"\"create a share link for TBC, x and y first\" proposes the link with its label, its pieces and its lens ({link?.Arguments})");
        Check.True(Intents.ForOwner("publish lantern-run", slugs) is { Tool: AssistantToolNames.PublishWork } p && p.Arguments.Contains("lantern-run", StringComparison.Ordinal),
            "\"publish x\" proposes publishing a piece that exists");
        Check.True(Intents.ForOwner("take down ledger please", slugs) is { Tool: AssistantToolNames.UnpublishWork },
            "\"take down x\" proposes taking it down");
        Check.True(Intents.ForOwner("publish nothing-here", slugs) is null, "a slug that is nobody's proposes nothing");
        Check.True(Intents.ForOwner("how many visits this week?", slugs) is null, "and a question is a question");
        Check.True(Intents.For(ConversationFace.Visitor, "publish ledger", slugs.Contains) is null, "a visitor's face has none of these");
    }

    private static WeeklyDigestJob Job(SqliteHarness harness, FixedClock clock, CopilotOptions options)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => harness.NewContext());
        var provider = services.BuildServiceProvider();
        return new WeeklyDigestJob(provider.GetRequiredService<IServiceScopeFactory>(), Options.Create(options), clock, NullLogger<WeeklyDigestJob>.Instance);
    }

    private static async Task<PortfolioId> Seed(SqliteHarness harness, FixedClock clock, DateOnly monday)
    {
        await using var db = harness.NewContext();

        var owner = User.Register(EmailAddress.Create("digest-owner@example.com").Value, "Owner", UserRole.Owner, clock).Value;
        var portfolio = Portfolio.Create(owner.Id, Slug.Create("digest-owner").Value,
            Profile.Create("Owner", "Developer").Value,
            ContactInfo.Create(EmailAddress.Create("digest-owner@example.com").Value).Value).Value;
        Check.Ok(portfolio.Publish(clock), "the digest's portfolio is published");

        var settings = NotificationSettings.Create(portfolio.Id).Value;
        Check.Ok(settings.Set(NotificationPreference.Create(NotificationKind.WeeklyDigest, new[] { Channel.Email }, null, Urgency.Low).Value),
            "the owner routes the digest to email");

        var weekBefore = monday.AddDays(-7);
        db.VisitDailyRollups.AddRange(
            VisitFixtures.Rollup(portfolio.Id, weekBefore, 200),
            VisitFixtures.Rollup(portfolio.Id, weekBefore.AddDays(2), 140, "news.ycombinator.com", "/work/ledger", cvDownloads: 3),
            VisitFixtures.Rollup(portfolio.Id, weekBefore.AddDays(-7), 243));

        db.Users.Add(owner);
        db.Portfolios.Add(portfolio);
        db.NotificationSettings.Add(settings);
        await db.SaveChangesAsync();
        return portfolio.Id;
    }

    private sealed class Recorder : INotificationSender
    {
        public (string Address, string Subject, string Body)? Sent { get; private set; }
        public Channel Channel => Channel.Email;
        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            Sent = (address, subject, body);
            return Task.FromResult(Result.Ok());
        }
    }
}
