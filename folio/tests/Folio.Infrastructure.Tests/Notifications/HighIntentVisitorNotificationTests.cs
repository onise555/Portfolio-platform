using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Portfolios;
using Folio.Domain.Users;
using Folio.Domain.Visits;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// SPEC 4.2's sentence, delivered: <em>"High interest — Berlin, from LinkedIn, 8 min, 3 case
/// studies, CV downloaded, now on Subtitle Translator."</em> The handler writes it from the event
/// alone, honours the owner's routing, and leaves out the parts that do not apply rather than
/// writing "none".
/// </summary>
public static class HighIntentVisitorNotificationTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Notifications / a visitor is showing high interest");

        var portfolioId = await Seed(harness, clock, "intent-owner", route: true);

        var sent = await Deliver(harness, new HighIntentVisitor(
            portfolioId, "tab-1", "DE", "www.linkedin.com", 8, 3, true, "/work/subtitle-translator", clock.UtcNow));

        Check.True(sent is not null, "the owner is told");

        // The sentence is the first paragraph; under it, when the site's address is known, the line
        // that says where to look ("See today's visits: https://.../admin/visits").
        const string expected = "High interest — DE, from www.linkedin.com, 8 min, 3 case studies, CV downloaded, now on /work/subtitle-translator";
        var sentence = Sentence(sent?.Body);
        Check.True(sentence == expected,
            sentence == expected ? "with SPEC 4.2's sentence, word for word" : $"the sentence drifted: {sent?.Body}");
        var open = OpenLine(sent?.Body);
        Check.True(open is null || open.EndsWith("/admin/visits", StringComparison.Ordinal),
            open is null ? "and no link where the site's address is not known" : $"and the link under it opens the visits ({open})");

        Check.True(sent?.Subject.Contains("high interest", StringComparison.OrdinalIgnoreCase) == true,
            "under a subject that says what it is");

        var sparse = await Deliver(harness, new HighIntentVisitor(
            portfolioId, "tab-2", null, null, 2, 1, false, null, clock.UtcNow));

        Check.True(Sentence(sparse?.Body) == "High interest — unknown country, 2 min, 1 case study",
            Sentence(sparse?.Body) == "High interest — unknown country, 2 min, 1 case study"
                ? "no referrer, no CV and no page are left out, and one case study is singular"
                : $"the sparse sentence is wrong: {sparse?.Body}");

        Check.True(HighIntentVisitorNotificationHandler.Georgian(new HighIntentVisitor(
                portfolioId, "tab-5", "GE", null, 6, 2, false, "/work/lantern-run", clock.UtcNow)) == "მაღალი ინტერესი — GE, 6 min, 2 ქეისი, ახლა კითხულობს: /work/lantern-run",
            "the Georgian says case study in Georgian, keeps the unit Latin, and hangs no case ending on a path");

        var unrouted = await Seed(harness, clock, "intent-quiet", route: false);
        var silence = await Deliver(harness, new HighIntentVisitor(
            unrouted, "tab-3", "GE", null, 9, 4, true, "/", clock.UtcNow));

        Check.True(silence is null, "and an owner who has not routed this kind hears nothing");
    }

    /// <summary>The notice's own words: everything before the closing "Label: address" line.</summary>
    internal static string? Sentence(string? body) => body?.Split("\n\n")[0];

    /// <summary>The closing "Label: https://..." line, or null when the notice carries none.</summary>
    internal static string? OpenLine(string? body)
    {
        var parts = body?.Split("\n\n");
        return parts is { Length: > 1 } && parts[^1].Contains(": http", StringComparison.Ordinal) ? parts[^1] : null;
    }

    private static async Task<PortfolioId> Seed(SqliteHarness harness, FixedClock clock, string slug, bool route)
    {
        await using var db = harness.NewContext();

        var owner = User.Register(
            EmailAddress.Create($"{slug}@example.com").Value, "Owner", UserRole.Owner, clock).Value;

        Check.Ok(owner.SetPreferences("UTC", "en", null), "the owner reads English, in UTC");

        var portfolio = Portfolio.Create(
            owner.Id, Slug.Create(slug).Value,
            Profile.Create("Owner", "Developer").Value,
            ContactInfo.Create(EmailAddress.Create($"{slug}@example.com").Value).Value).Value;

        var settings = NotificationSettings.Create(portfolio.Id).Value;

        if (route)
        {
            Check.Ok(settings.Set(NotificationPreference.Create(
                    NotificationKind.HighIntentVisitor, new[] { Channel.Email }, null, Urgency.Low).Value),
                "and routes high-interest alerts to email at any hour");
        }

        db.Users.Add(owner);
        db.Portfolios.Add(portfolio);
        db.NotificationSettings.Add(settings);
        await db.SaveChangesAsync();

        return portfolio.Id;
    }

    private static async Task<(string Address, string Subject, string Body)?> Deliver(
        SqliteHarness harness, HighIntentVisitor payload)
    {
        await using var db = harness.NewContext();
        var recorder = new Recorder();

        var handler = new HighIntentVisitorNotificationHandler(
            db, new INotificationSender[] { recorder }, NullLogger<HighIntentVisitorNotificationHandler>.Instance);

        await handler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(HighIntentVisitor),
            Payload = JsonStore.WriteObject(payload),
            OccurredAt = payload.OccurredAt,
        }, CancellationToken.None);

        return recorder.Sent;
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
