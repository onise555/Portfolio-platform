using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Feedbacks;
using Folio.Domain.Notifications;
using Folio.Domain.Portfolios;
using Folio.Domain.Users;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// An owner is written to, at their own address, in the language they asked for.
///
/// <para><c>User.Locale</c> was settable from the day it was written and nothing ever read it.
/// An owner could put the whole site into Georgian, set their own preference to Georgian, and
/// still be emailed in English about their own work - the twelfth instance in this codebase of a
/// field that persists correctly and is never joined to the one call that would use it.</para>
///
/// <para>Driven through the real handler rather than by calling the text helper, because the
/// helper was never the part that was missing.</para>
/// </summary>
public static class NotificationLanguageTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Notifications / written in the owner's language");

        var georgian = await Seed(harness, clock, "ka", "ka-owner");
        var english = await Seed(harness, clock, "en", "en-owner");

        var toGeorgian = await Deliver(harness, georgian);
        Check.True(toGeorgian is not null, "the Georgian owner is notified at all");

        // Every channel but Telegram was handed an empty address, so EmailSender refused, the
        // refusal was thrown, and the outbox retried it five times and parked it. Not one email
        // notification could ever have arrived - and the log read like a broken SMTP server
        // rather than a missing lookup. Asserted before the language, because language does not
        // matter in a message nobody receives.
        Check.True(toGeorgian!.Value.Address == "ka-owner@example.com",
            $"and it is addressed to them (got \"{toGeorgian.Value.Address}\")");
        Check.True(toGeorgian!.Value.Subject == "ახალი გამოხმაურება",
            $"and the subject is Georgian (got \"{toGeorgian.Value.Subject}\")");
        Check.True(toGeorgian.Value.Body.Contains("მოდერაცია", StringComparison.Ordinal),
            $"as is the body (got \"{toGeorgian.Value.Body}\")");

        // The other half of the rule, and the half a one-sided test would have missed: setting a
        // locale must change the language, not merely be read. An implementation that returned
        // Georgian to everybody would pass every assertion above.
        var toEnglish = await Deliver(harness, english);
        Check.True(toEnglish is not null, "the English owner is notified too");
        Check.True(toEnglish!.Value.Subject == "New feedback",
            $"and still reads English (got \"{toEnglish.Value.Subject}\")");

        // A channel with nowhere to deliver must be skipped rather than parked. Parking is
        // terminal: on a deployment whose Email settings were not filled in yet, every
        // notification would have retried five times and died there, and configuring SMTP
        // afterwards would not have released one of them. Asserted by routing to a channel that
        // has no address anywhere in the system.
        var silent = await Seed(harness, clock, "en", "sms-owner", Channel.Sms);
        var nothing = await Deliver(harness, silent);

        Check.True(nothing is null,
            "a channel with no address delivers nothing, and does not throw its way into the outbox");
    }

    /// <summary>A portfolio whose owner asked to be written to in one language.</summary>
    private static async Task<PortfolioId> Seed(
        SqliteHarness harness, FixedClock clock, string locale, string slug,
        Channel channel = Channel.Email)
    {
        await using var db = harness.NewContext();

        var owner = User.Register(
            EmailAddress.Create($"{slug}@example.com").Value, "Owner", UserRole.Owner, clock).Value;

        Check.Ok(owner.SetPreferences("UTC", locale, null), $"the owner asks for {locale}");

        var portfolio = Portfolio.Create(
            owner.Id, Slug.Create(slug).Value,
            Profile.Create("Owner", "Developer").Value,
            ContactInfo.Create(EmailAddress.Create($"{slug}@example.com").Value).Value).Value;

        var settings = NotificationSettings.Create(portfolio.Id).Value;

        // Email, every urgency, no quiet hours - so routing cannot be the reason nothing arrives.
        Check.Ok(settings.Set(NotificationPreference.Create(
                NotificationKind.NewFeedback, new[] { channel }, null, Urgency.Low).Value),
            $"and routes feedback to {channel} at any hour");

        db.Users.Add(owner);
        db.Portfolios.Add(portfolio);
        db.NotificationSettings.Add(settings);
        await db.SaveChangesAsync();

        return portfolio.Id;
    }

    /// <summary>What the owner reads before the text: who, the stars, the piece, where from, how to reach them.</summary>
    public static void NoticeDetails()
    {
        Check.Section("Notifications / the feedback notice says who, what, where from");

        var clock = new FixedClock();
        var feedback = Feedback.Submit(PortfolioId.New(), FeedbackPolicy.Default, FeedbackTarget.ForPortfolio(),
            FeedbackKind.Testimonial, Author.Create("Nino", EmailAddress.Create("nino@example.com").Value, context: "Client").Value,
            Rating.Create(4).Value, FeedbackBody.Create("Delivered on time.").Value, clock,
            origin: FeedbackOrigin.From("DE", "https://www.linkedin.com/feed/", "folio.example")).Value;

        var english = FeedbackNotificationHandler.English(feedback, "Signal Loss (/work/signal-loss)");
        Check.True(english == "Nino (Client) · ★★★★☆ · testimonial\nAbout: Signal Loss (/work/signal-loss)\nFrom DE, via www.linkedin.com\nContact: nino@example.com\n\nDelivered on time.",
            $"the English notice ({english.Replace("\n", " | ")})");
        var georgian = FeedbackNotificationHandler.Georgian(feedback, null);
        Check.True(georgian.StartsWith("Nino (Client) · ★★★★☆ · რეკომენდაცია\nDE-დან, www.linkedin.com-ით\nკონტაქტი: nino@example.com", StringComparison.Ordinal),
            $"and the Georgian one, without a piece when there is none ({georgian.Split('\n')[0]})");

        var bare = Feedback.Submit(PortfolioId.New(), FeedbackPolicy.Default, FeedbackTarget.ForPortfolio(),
            FeedbackKind.Question, Author.Create("Anon").Value, null, FeedbackBody.Create("Which renderer?").Value, clock).Value;
        Check.True(FeedbackNotificationHandler.English(bare, null) == "Anon · question\n\nWhich renderer?",
            "a bare question says only what it knows");
        Check.True(FeedbackNotificationHandler.Origin(FeedbackOrigin.From(null, "https://folio.example/work/folio", "folio.example"), english: true) == "On /work/folio",
            "a form on this site names the page");
    }

    /// <summary>Drives the real handler the way the dispatcher would, and records what went out.</summary>
    private static async Task<(string Address, string Subject, string Body)?> Deliver(
        SqliteHarness harness, PortfolioId portfolioId)
    {
        await using var db = harness.NewContext();
        var recorder = new Recorder();

        var handler = new FeedbackNotificationHandler(
            db, new INotificationSender[] { recorder },
            NullLogger<FeedbackNotificationHandler>.Instance);

        // No feedback row behind the id, which is the "waiting for moderation" branch. That is
        // deliberate: it is the message this system writes entirely by itself, so nothing a
        // visitor typed can be mistaken for a translation.
        await handler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(Domain.Feedbacks.FeedbackSubmitted),
            Payload = JsonStore.WriteObject(
                new Domain.Feedbacks.FeedbackSubmitted(
                    new FeedbackId(Guid.NewGuid()), portfolioId, DateTimeOffset.UtcNow)),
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
