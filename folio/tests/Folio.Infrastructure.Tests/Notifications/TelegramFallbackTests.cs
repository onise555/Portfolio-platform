using Folio.Application.Abstractions;
using Folio.Domain.Common;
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
/// When Telegram is down, the owner still hears - by mail, in the same pass.
///
/// <para>SPEC 9's degradation matrix has one row for Telegram and it says "switch to mail". What
/// the handler did instead was throw on the first channel, which the outbox turned into five
/// retries over half an hour and then a parked message. The owner's email address was known the
/// whole time; it was never tried. These drive the real handler with a Telegram sender that
/// fails on purpose and an email sender that records, and assert the one thing that matters:
/// the same subject and body reach the address, and only when that fails too does the outbox
/// get the message back.</para>
/// </summary>
public static class TelegramFallbackTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Notifications / Telegram down, email instead");

        var telegramOnly = await Seed(harness, clock, "fallback-owner", Channel.Telegram);

        // ---- the ordinary case: Telegram fails, the mail goes ----
        var telegram = new Telegram(fails: true);
        var email = new Email();

        var threw = await Deliver(harness, telegramOnly, telegram, email);

        Check.True(!threw, "a failed Telegram delivery no longer throws its way into the outbox");

        Check.True(email.Sent is not null,
            email.Sent is not null
                ? "the same notice is sent by email in the same pass"
                : "nothing was mailed - the owner's address was known and the message parked anyway");

        Check.True(email.Sent?.Address == "fallback-owner@example.com",
            $"to the owner's own address ({email.Sent?.Address})");

        Check.True(email.Sent?.Subject == "New feedback"
                   && email.Sent?.Body.Contains("moderation", StringComparison.Ordinal) == true,
            "with the subject and body Telegram would have carried");

        Check.True(telegram.Calls == 1, "and the Telegram failure was still attempted and recorded");

        // ---- both down: the outbox gets it back ----
        var bothFail = await Deliver(harness, telegramOnly, new Telegram(fails: true), new Email(fails: true));

        Check.True(bothFail,
            bothFail
                ? "when the mail fails as well, the handler throws so the outbox retries"
                : "both channels failed and the message was marked delivered - nobody will ever "
                  + "learn it did not arrive");

        // ---- Telegram fine: no fallback, no second message ----
        var fine = new Email();
        await Deliver(harness, telegramOnly, new Telegram(fails: false), fine);

        Check.True(fine.Sent is null, "a Telegram delivery that works is not also mailed");

        // ---- email already routed: one mail, not two, and no throw ----
        var both = await Seed(harness, clock, "fallback-both", Channel.Telegram, Channel.Email);
        var routed = new Email();
        var routedThrew = await Deliver(harness, both, new Telegram(fails: true), routed);

        Check.True(!routedThrew && routed.Calls == 1,
            $"an owner who routes to both gets the one email they asked for, not two "
            + $"({routed.Calls} sent{(routedThrew ? ", and it threw" : "")})");

        // ---- SMTP not configured: "sent" would be a lie, so the outbox keeps it ----
        var unconfigured = await Deliver(
            harness, telegramOnly, new Telegram(fails: true), new Email(configured: false));

        Check.True(unconfigured,
            unconfigured
                ? "an unconfigured email sender does not count as a fallback, so the message is retried"
                : "an email sender with no SMTP host answered success and the message was marked "
                  + "delivered to nobody");
    }

    private static async Task<PortfolioId> Seed(
        SqliteHarness harness, FixedClock clock, string slug, params Channel[] channels)
    {
        await using var db = harness.NewContext();

        var owner = User.Register(
            EmailAddress.Create($"{slug}@example.com").Value, "Owner", UserRole.Owner, clock).Value;

        var portfolio = Portfolio.Create(
            owner.Id, Slug.Create(slug).Value,
            Profile.Create("Owner", "Developer").Value,
            ContactInfo.Create(EmailAddress.Create($"{slug}@example.com").Value).Value).Value;

        var settings = NotificationSettings.Create(portfolio.Id).Value;

        Check.Ok(settings.ConnectTelegram("424242"), "the owner has connected Telegram");
        Check.Ok(settings.Set(NotificationPreference.Create(
                NotificationKind.NewFeedback, channels, null, Urgency.Low).Value),
            $"and routes feedback to {string.Join(" and ", channels)}");

        db.Users.Add(owner);
        db.Portfolios.Add(portfolio);
        db.NotificationSettings.Add(settings);
        await db.SaveChangesAsync();

        return portfolio.Id;
    }

    /// <summary>Drives the real handler; true when it threw, which is what the outbox sees.</summary>
    private static async Task<bool> Deliver(
        SqliteHarness harness, PortfolioId portfolioId, params INotificationSender[] senders)
    {
        await using var db = harness.NewContext();

        var handler = new FeedbackNotificationHandler(
            db, senders, NullLogger<FeedbackNotificationHandler>.Instance);

        try
        {
            await handler.Handle(new OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(Domain.Feedbacks.FeedbackSubmitted),
                Payload = JsonStore.WriteObject(
                    new Domain.Feedbacks.FeedbackSubmitted(
                        new FeedbackId(Guid.NewGuid()), portfolioId, DateTimeOffset.UtcNow)),
            }, CancellationToken.None);

            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private sealed class Telegram : INotificationSender
    {
        private readonly bool _fails;

        public Telegram(bool fails) => _fails = fails;

        public int Calls { get; private set; }

        public Channel Channel => Channel.Telegram;

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            Calls++;

            return Task.FromResult(_fails
                ? Result.Fail(new Error("telegram.unreachable", "Telegram could not be reached."))
                : Result.Ok());
        }
    }

    private sealed class Email : INotificationSender, IOptionalSender
    {
        private readonly bool _fails;

        public Email(bool fails = false, bool configured = true)
        {
            _fails = fails;
            IsConfigured = configured;
        }

        public (string Address, string Subject, string Body)? Sent { get; private set; }

        public int Calls { get; private set; }

        public bool IsConfigured { get; }

        public Channel Channel => Channel.Email;

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            Calls++;

            if (_fails)
                return Task.FromResult(Result.Fail(
                    new Error("email.unreachable", "The mail server could not be reached.")));

            Sent = (address, subject, body);
            return Task.FromResult(Result.Ok());
        }
    }
}
