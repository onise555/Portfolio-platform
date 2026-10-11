using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Portfolios;
using Folio.Domain.Users;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// SMS reaches the phone, web push reaches every browser, and both survive the round trip.
///
/// <para>Two channels that existed end to end except for the one thing a delivery needs. The
/// senders took an address and the handler handed them an empty string, because the settings
/// had nowhere to keep one; the language test even pinned the result - "a channel with no
/// address delivers nothing" - as the best that could be said. These are the other half: an
/// owner with a number and two browsers, and a notice that reaches all three.</para>
///
/// <para>The round trip is checked here too, and the shape of what is stored, because the two
/// addresses joined the row's existing JSON column rather than the table. A row written before
/// they existed is a bare list; it has to read as rules with no phone and no browsers, and not
/// as an error on the first notice after a deploy.</para>
/// </summary>
public static class SmsAndPushDeliveryTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Notifications / SMS to the phone, web push to every browser");

        var portfolioId = await Seed(harness, clock);

        var sms = new Recorder(Channel.Sms);
        var push = new Recorder(Channel.WebPush);

        await Deliver(harness, portfolioId, sms, push);

        Check.True(sms.Sent.Count == 1 && sms.Sent[0].Address == "+995555123456",
            sms.Sent.Count == 1
                ? $"the SMS goes to the number the owner gave ({sms.Sent[0].Address})"
                : $"{sms.Sent.Count} SMS went out");

        Check.True(push.Sent.Count == 2,
            $"web push goes to every subscribed browser ({push.Sent.Count} for 2)");

        Check.True(push.Sent.Select(s => s.Address).OrderBy(a => a, StringComparer.Ordinal)
                .SequenceEqual(new[] { "https://push.example/laptop", "https://push.example/phone" }),
            "each at its own endpoint");

        Check.True(push.Sent.All(s => s.Subject == "New feedback"),
            "with the same notice the other channels carry");

        // A lock screen gets the brief: who, what kind and their words - not the contact line and
        // the origin, which once filled the SMS and left the visitor's words out of it.
        FeedbackId noteId;
        await using (var db = harness.NewContext())
        {
            var note = Domain.Feedbacks.Feedback.Submit(portfolioId,
                new Domain.Feedbacks.FeedbackPolicy(AcceptsFeedback: true, RequiresApproval: true, AllowsAnonymous: true, RequiresRating: false),
                Domain.Feedbacks.FeedbackTarget.ForPortfolio(), Domain.Feedbacks.FeedbackKind.PrivateNote,
                Domain.Feedbacks.Author.Create("Nino", EmailAddress.Create("nino@example.com").Value).Value, null,
                Domain.Feedbacks.FeedbackBody.Create("Could we talk in November?").Value, clock).Value;
            db.Feedbacks.Add(note);
            await db.SaveChangesAsync();
            noteId = note.Id;
        }

        var briefSms = new Recorder(Channel.Sms);
        var briefPush = new Recorder(Channel.WebPush);
        await Deliver(harness, portfolioId, noteId, briefSms, briefPush);
        Check.True(briefSms.Sent.Count == 1 && briefSms.Sent[0].Body.StartsWith("Nino · private note. Could we talk in November?", StringComparison.Ordinal)
                   && !briefSms.Sent[0].Body.Contains("Contact:", StringComparison.Ordinal)
                   && briefPush.Sent.All(p => p.Body == briefSms.Sent[0].Body),
            $"an SMS and a push say the brief: who, what kind, their words ({(briefSms.Sent.Count > 0 ? briefSms.Sent[0].Body : "nothing")})");

        Check.Section("Notifications / the addresses survive the round trip");

        await using (var db = harness.NewContext())
        {
            var reloaded = await db.NotificationSettings.AsNoTracking()
                .FirstAsync(s => s.PortfolioId == portfolioId);

            Check.True(reloaded.PhoneNumber == "+995555123456", "the phone number is read back");
            Check.True(reloaded.PushSubscriptions.Count == 2
                       && reloaded.PushSubscriptions.All(s => s.P256dh.Length > 0 && s.Auth.Length > 0),
                "and the browsers, with their keys");
            Check.True(reloaded.Preferences.Count == 1, "beside the rules that were always there");
        }

        // A change to one part is a change to the column. The aggregate composes the document on
        // every read, so this is the test that the comparer notices a real difference - and the
        // next one that it does not invent one.
        await using (var db = harness.NewContext())
        {
            var settings = await db.NotificationSettings.FirstAsync(s => s.PortfolioId == portfolioId);
            Check.Ok(settings.ClearPhoneNumber(), "the owner clears the number");
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var reloaded = await db.NotificationSettings.AsNoTracking()
                .FirstAsync(s => s.PortfolioId == portfolioId);

            Check.True(reloaded.PhoneNumber is null && reloaded.PushSubscriptions.Count == 2,
                "and the saved row shows that and nothing else changed");
        }

        await using (var db = harness.NewContext())
        {
            var settings = await db.NotificationSettings.FirstAsync(s => s.PortfolioId == portfolioId);
            var written = await db.SaveChangesAsync();

            Check.True(written == 0,
                written == 0
                    ? "loading and saving untouched writes nothing"
                    : $"an untouched row was written {written} time(s) - the comparer sees a change in every read");
        }

        Check.Section("Notifications / a row from before the addresses existed still reads");

        var legacy = await SeedLegacy(harness, clock);

        await using (var db = harness.NewContext())
        {
            var reloaded = await db.NotificationSettings.AsNoTracking()
                .FirstAsync(s => s.PortfolioId == legacy);

            Check.True(reloaded.Preferences.Count == 1
                       && reloaded.Preferences[0].Kind == NotificationKind.LinkRotted,
                "the rules a bare list held are read");
            Check.True(reloaded.PhoneNumber is null && reloaded.PushSubscriptions.Count == 0,
                "with no phone and no browsers, which is what that row meant");
        }
    }

    private static async Task<PortfolioId> Seed(SqliteHarness harness, FixedClock clock)
    {
        await using var db = harness.NewContext();

        var owner = User.Register(
            EmailAddress.Create("sms-push-owner@example.com").Value, "Owner", UserRole.Owner, clock).Value;

        var portfolio = Portfolio.Create(
            owner.Id, Slug.Create("sms-push-owner").Value,
            Profile.Create("Owner", "Developer").Value,
            ContactInfo.Create(EmailAddress.Create("sms-push-owner@example.com").Value).Value).Value;

        var settings = NotificationSettings.Create(portfolio.Id).Value;

        Check.Ok(settings.SetPhoneNumber("+995 555 12 34 56"), "the owner gives a phone number");
        Check.Ok(settings.AddPushSubscription("https://push.example/phone", "p-key", "p-auth", clock),
            "subscribes their phone's browser");
        Check.Ok(settings.AddPushSubscription("https://push.example/laptop", "l-key", "l-auth", clock),
            "and their laptop's");
        Check.Ok(settings.Set(NotificationPreference.Create(
                NotificationKind.NewFeedback, new[] { Channel.Sms, Channel.WebPush }, null, Urgency.Low).Value),
            "and routes feedback to both channels at any hour");

        db.Users.Add(owner);
        db.Portfolios.Add(portfolio);
        db.NotificationSettings.Add(settings);
        await db.SaveChangesAsync();

        return portfolio.Id;
    }

    /// <summary>A row the way every row was written before the phone and the browsers existed.</summary>
    private static async Task<PortfolioId> SeedLegacy(SqliteHarness harness, FixedClock clock)
    {
        var portfolioId = PortfolioId.New();

        await using var db = harness.NewContext();

        var settings = NotificationSettings.Create(portfolioId).Value;
        settings.Set(NotificationPreference.Create(
            NotificationKind.LinkRotted, new[] { Channel.Email }, null, Urgency.Normal).Value);

        db.NotificationSettings.Add(settings);
        await db.SaveChangesAsync();

        // Straight into the column, bypassing the converter: this is the shape on disk that the
        // reader has to accept, and writing it through the model would re-run the writer.
        const string bareList =
            "[{\"Kind\":\"LinkRotted\",\"Channels\":[\"Email\"],\"QuietFrom\":null,\"QuietTo\":null,\"MinimumUrgency\":\"Normal\"}]";

        await db.Database.ExecuteSqlRawAsync(
            "UPDATE NotificationSettings SET PreferencesJson = {0} WHERE Id = {1}",
            bareList, settings.Id.Value);

        return portfolioId;
    }

    private static Task Deliver(
        SqliteHarness harness, PortfolioId portfolioId, params INotificationSender[] senders) =>
        Deliver(harness, portfolioId, new FeedbackId(Guid.NewGuid()), senders);

    private static async Task Deliver(
        SqliteHarness harness, PortfolioId portfolioId, FeedbackId feedbackId, params INotificationSender[] senders)
    {
        await using var db = harness.NewContext();

        var handler = new FeedbackNotificationHandler(
            db, senders, NullLogger<FeedbackNotificationHandler>.Instance);

        await handler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(Domain.Feedbacks.FeedbackSubmitted),
            Payload = JsonStore.WriteObject(
                new Domain.Feedbacks.FeedbackSubmitted(feedbackId, portfolioId, DateTimeOffset.UtcNow)),
        }, CancellationToken.None);
    }

    private sealed class Recorder : INotificationSender
    {
        public Recorder(Channel channel) => Channel = channel;

        public List<(string Address, string Subject, string Body)> Sent { get; } = new();

        public Channel Channel { get; }

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            Sent.Add((address, subject, body));
            return Task.FromResult(Result.Ok());
        }
    }
}
