using Folio.Application.Abstractions;
using Folio.Domain.Common;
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
/// The buttons SPEC 5 chose Telegram for, and the door the presses come back through.
///
/// <para>Three things, each proved on its own because each can fail on its own. The feedback
/// notice has to name its actions, or the sender has nothing to draw. The sender has to turn
/// them into an inline keyboard and the text into something Telegram will not refuse - the old
/// Markdown broke on an underscore in a visitor's sentence. And the webhook gate has to let
/// Telegram in and nobody else, which is the whole authorization of an endpoint that approves
/// feedback with no session on it.</para>
/// </summary>
public static class TelegramButtonsTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Telegram / a feedback notice carries its buttons");

        var portfolioId = await Seed(harness, clock);
        var pending = await Submit(harness, clock, portfolioId, requiresApproval: true);

        var keyboard = new ActionRecorder();
        await Deliver(harness, pending, keyboard);

        Check.True(keyboard.Actions is { Count: 3 },
            keyboard.Actions is { Count: 3 }
                ? "a pending piece of feedback goes out with three actions"
                : $"expected three actions, got {keyboard.Actions?.Count.ToString() ?? "none - the plain Send was used"}");

        var data = keyboard.Actions?.Select(a => a.Data).ToList() ?? new List<string>();

        Check.True(data.Contains($"fb:approve:{pending.Value:N}")
                   && data.Contains($"fb:reject:{pending.Value:N}")
                   && data.Contains($"fb:reply:{pending.Value:N}"),
            "approve, reject and reply, each naming the feedback it is about");

        Check.True(keyboard.Actions?.Select(a => a.Label).SequenceEqual(new[] { "Approve", "Reject", "Reply" }) == true,
            $"labelled in the owner's language ({string.Join(", ", keyboard.Actions?.Select(a => a.Label) ?? Array.Empty<string>())})");

        // Feedback a policy publishes on arrival has nothing to approve. The one button that
        // still makes sense is the one that writes back.
        var published = await Submit(harness, clock, portfolioId, requiresApproval: false);
        var replyOnly = new ActionRecorder();
        await Deliver(harness, published, replyOnly);

        Check.True(replyOnly.Actions?.Select(a => a.Label).SequenceEqual(new[] { "Reply" }) == true,
            "feedback that was published on arrival offers only a reply");

        // Reply is offered where the words can land: on the page, or in the author's inbox.
        var nowhere = new ActionRecorder();
        await Deliver(harness, await Submit(harness, clock, portfolioId, requiresApproval: true, email: null), nowhere);
        Check.True(nowhere.Actions?.Select(a => a.Label).SequenceEqual(new[] { "Approve", "Reject" }) == true,
            $"a pending question with no address to answer offers no reply ({string.Join(", ", nowhere.Actions?.Select(a => a.Label) ?? Array.Empty<string>())})");

        var testimonial = new ActionRecorder();
        await Deliver(harness, await Submit(harness, clock, portfolioId, requiresApproval: true, kind: FeedbackKind.Testimonial), testimonial);
        Check.True(testimonial.Actions?.Select(a => a.Label).SequenceEqual(new[] { "Approve", "Reject" }) == true,
            "and a testimonial waiting for approval is approved first: a reply under it is refused until then");

        Check.True(TelegramWebhookProcessor.Redrawn("New feedback\n\nDato <wrote> & left.") == "<b>New feedback</b>\n\nDato &lt;wrote&gt; &amp; left.",
            "a decided notice is redrawn with its subject still in bold, from the plain text Telegram hands back");

        Check.Section("Telegram / the sender draws the keyboard and escapes the text");

        var wire = new FakeClient();
        var sender = new TelegramSender(wire, NullLogger<TelegramSender>.Instance);

        var sent = await sender.Send("424242", "New feedback", "Dato wrote: a < b & c_d *e*",
            new[] { new NotificationAction("Approve", "fb:approve:x"), new NotificationAction("Reject", "fb:reject:x") },
            CancellationToken.None);

        Check.Ok(sent, "a message with actions is sent");
        Check.True(wire.Last?.Markup?.Buttons?.Count == 2
                   && wire.Last?.Markup?.Buttons?[0].CallbackData == "fb:approve:x",
            "as an inline keyboard whose buttons carry the callback data");
        Check.True(wire.Last?.Html == "<b>New feedback</b>\n\nDato wrote: a &lt; b &amp; c_d *e*",
            $"with the subject in bold and the body escaped for HTML, not Markdown ({wire.Last?.Html})");

        await sender.Send("424242", "Plain", "no buttons", CancellationToken.None);
        Check.True(wire.Last?.Markup is null, "and a message without actions sends no keyboard at all");

        Check.Section("Telegram / the webhook gate");

        var closed = new TelegramOptions { BotToken = "token" };
        Check.True(TelegramWebhookGate.Check(closed, "anything") == TelegramWebhookAdmission.NotConfigured,
            "with no secret configured the route is not open, whatever is presented");

        var open = new TelegramOptions { BotToken = "token", WebhookSecret = "s3cret" };
        Check.True(TelegramWebhookGate.Check(open, null) == TelegramWebhookAdmission.Refused,
            "a missing token is refused");
        Check.True(TelegramWebhookGate.Check(open, "s3cre") == TelegramWebhookAdmission.Refused,
            "a wrong one is refused");
        Check.True(TelegramWebhookGate.Check(open, "s3cret") == TelegramWebhookAdmission.Accepted,
            "and the right one is let in");
    }

    private static async Task<PortfolioId> Seed(SqliteHarness harness, FixedClock clock)
    {
        await using var db = harness.NewContext();

        var owner = User.Register(
            EmailAddress.Create("buttons-owner@example.com").Value, "Owner", UserRole.Owner, clock).Value;

        var portfolio = Portfolio.Create(
            owner.Id, Slug.Create("buttons-owner").Value,
            Profile.Create("Owner", "Developer").Value,
            ContactInfo.Create(EmailAddress.Create("buttons-owner@example.com").Value).Value).Value;

        var settings = NotificationSettings.Create(portfolio.Id).Value;

        Check.Ok(settings.ConnectTelegram("424242"), "the owner has connected Telegram");
        Check.Ok(settings.Set(NotificationPreference.Create(
                NotificationKind.NewFeedback, new[] { Channel.Telegram }, null, Urgency.Low).Value),
            "and routes feedback to it at any hour");

        db.Users.Add(owner);
        db.Portfolios.Add(portfolio);
        db.NotificationSettings.Add(settings);
        await db.SaveChangesAsync();

        return portfolio.Id;
    }

    private static async Task<FeedbackId> Submit(
        SqliteHarness harness, FixedClock clock, PortfolioId portfolioId, bool requiresApproval,
        FeedbackKind kind = FeedbackKind.Question, string? email = "dato@example.com")
    {
        await using var db = harness.NewContext();

        var policy = new FeedbackPolicy(
            AcceptsFeedback: true, RequiresApproval: requiresApproval, AllowsAnonymous: true, RequiresRating: false);

        var author = email is null
            ? Author.Create("Dato").Value
            : Author.Create("Dato", EmailAddress.Create(email).Value).Value;

        var feedback = Feedback.Submit(
            portfolioId, policy, FeedbackTarget.ForPortfolio(), kind, author, null,
            FeedbackBody.Create("Is the ledger project open source?").Value, clock).Value;

        db.Feedbacks.Add(feedback);
        await db.SaveChangesAsync();

        return feedback.Id;
    }

    private static async Task Deliver(SqliteHarness harness, FeedbackId feedbackId, ActionRecorder recorder)
    {
        await using var db = harness.NewContext();

        var portfolioId = db.Feedbacks.Where(f => f.Id == feedbackId).Select(f => f.PortfolioId).First();

        var handler = new FeedbackNotificationHandler(
            db, new INotificationSender[] { recorder }, NullLogger<FeedbackNotificationHandler>.Instance);

        await handler.Handle(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            Type = nameof(FeedbackSubmitted),
            Payload = JsonStore.WriteObject(new FeedbackSubmitted(feedbackId, portfolioId, DateTimeOffset.UtcNow)),
        }, CancellationToken.None);
    }

    /// <summary>A Telegram-shaped sender that records which overload was used, and what with.</summary>
    private sealed class ActionRecorder : IActionableNotificationSender
    {
        public IReadOnlyList<NotificationAction>? Actions { get; private set; }

        public Channel Channel => Channel.Telegram;

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct) =>
            Task.FromResult(Result.Ok());

        public Task<Result> Send(
            string address, string subject, string body,
            IReadOnlyList<NotificationAction> actions, CancellationToken ct)
        {
            Actions = actions;
            return Task.FromResult(Result.Ok());
        }
    }

    private sealed class FakeClient : ITelegramClient
    {
        public (string ChatId, string Html, TelegramReplyMarkup? Markup)? Last { get; private set; }

        public bool IsConfigured => true;

        public Task<Result> SendMessage(string chatId, string html, TelegramReplyMarkup? markup, CancellationToken ct)
        {
            Last = (chatId, html, markup);
            return Task.FromResult(Result.Ok());
        }

        public Task<Result> AnswerCallbackQuery(string callbackQueryId, string? text, CancellationToken ct) =>
            Task.FromResult(Result.Ok());

        public Task<Result> EditMessageText(string chatId, long messageId, string html, CancellationToken ct) =>
            Task.FromResult(Result.Ok());

        public Task<Result<string>> GetMe(CancellationToken ct) => Task.FromResult(Result<string>.Ok("folio_test_bot"));

        public Task<Result> SetWebhook(string url, string secretToken, CancellationToken ct) => Task.FromResult(Result.Ok());

        public Task<Result<TelegramWebhookInfo>> GetWebhookInfo(CancellationToken ct) =>
            Task.FromResult(Result<TelegramWebhookInfo>.Ok(new TelegramWebhookInfo(null, 0, null, null)));
    }
}
