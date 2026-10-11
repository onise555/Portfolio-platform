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
/// "Sign-ins from a new device", as the people it is for read it: the owner through the channel
/// they chose, with a button that ends the session; the same notice without the button once the
/// session is already over; and somebody who helps - and so has no settings - by email, once.
/// </summary>
public static class NewDeviceSignInTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("New device / the owner is told where, and can end it");

        var owner = User.Register(EmailAddress.Create("device-owner@example.com").Value, "Owner", UserRole.Owner, clock).Value;
        var helper = User.Register(EmailAddress.Create("device-helper@example.com").Value, "Nino", UserRole.Collaborator, clock).Value;

        var portfolio = Portfolio.Create(
            owner.Id, Slug.Create("device-owner").Value,
            Profile.Create("Owner", "Developer").Value,
            ContactInfo.Create(EmailAddress.Create("device-owner@example.com").Value).Value).Value;

        var settings = NotificationSettings.Create(portfolio.Id).Value;
        settings.ConnectTelegram("515151");
        Check.Ok(settings.Set(NotificationPreference.Create(
                NotificationKind.NewDeviceSignIn, new[] { Channel.Telegram }, QuietHours.Create(new TimeOnly(0, 0), new TimeOnly(23, 59)).Value, Urgency.Low).Value),
            "the owner routes new-device notices to Telegram, with quiet hours over the whole day");

        var digest = SignInSession.DigestOf("a-browser-nobody-has-seen");
        var device = SignInDevice.FromUserAgent("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Safari/605.1.15");
        var session = SignInSession.Start(owner.Id, digest, device, "Kutaisi", "GE", false, owner.SecurityStamp, true, clock).Value;
        var helperSession = SignInSession.Start(helper.Id, digest, device, null, "DE", false, helper.SecurityStamp, true, clock).Value;

        // Read before saving: the outbox takes the events off the aggregates as it writes them.
        var raised = session.DomainEvents.OfType<SignedInFromNewDevice>().Single();
        var helperRaised = helperSession.DomainEvents.OfType<SignedInFromNewDevice>().Single();

        await using (var db = harness.NewContext())
        {
            db.Users.AddRange(owner, helper);
            db.Portfolios.Add(portfolio);
            db.NotificationSettings.Add(settings);
            db.SignInSessions.AddRange(session, helperSession);
            await db.SaveChangesAsync();
        }

        var telegram = new Keyboard();
        var mail = new Mail();
        await Notice(harness, raised, telegram, mail);

        Check.True(telegram.Sent is { Address: "515151" } sent
                   && sent.Subject == "New sign-in to your Folio account"
                   && sent.Body.Contains("Mac · Safari, from Kutaisi, GE", StringComparison.Ordinal),
            $"the notice names the device, the browser and the place ({telegram.Sent?.Body})");
        Check.True(telegram.Actions is [{ Label: "Not me - sign it out" } button] && button.Data == $"ss:end:{session.Id.Value:N}",
            "with one button, which ends exactly that session");
        Check.True(telegram.Sent is not null,
            "high urgency: quiet hours do not hold it, because the morning is too late for a stranger's sign-in");
        Check.True(mail.Sent is null, "and the owner, who has settings, is not also emailed directly");

        await Direct(harness, raised, mail);
        Check.True(mail.Sent is null, "the direct email leaves an account that owns a portfolio to its own settings");

        Check.Section("New device / once the session is over, the notice says so");

        await using (var db = harness.NewContext())
        {
            var stored = await db.SignInSessions.FindAsync(session.Id);
            stored!.End(clock);
            await db.SaveChangesAsync();
        }

        var late = new Keyboard();
        await Notice(harness, raised, late, new Mail());
        Check.True(late.Sent?.Body.Contains("has since been signed out", StringComparison.Ordinal) == true && late.Actions is null,
            "a notice delivered after the session ended says it is over, and offers nothing to press");

        Check.Section("New device / somebody who helps is written to directly");

        var helperMail = new Mail();
        await Notice(harness, helperRaised, new Keyboard(), helperMail);
        Check.True(helperMail.Sent is null, "the routed notice has no portfolio to route a helper's sign-in through");

        await Direct(harness, helperRaised, helperMail);
        Check.True(helperMail.Sent is { Address: "device-helper@example.com" } m
                   && m.Body.Contains("Mac · Safari, from DE", StringComparison.Ordinal)
                   && m.Body.Contains("/admin/account#sessions", StringComparison.Ordinal)
                   && m.Body.Contains("თქვენს Folio-ს ანგარიშში შევიდნენ", StringComparison.Ordinal),
            $"so the email goes to their own address, in both languages, with the way to see their sessions ({helperMail.Sent?.Address})");

        var refused = false;
        try { await Direct(harness, helperRaised, new Mail(fails: true)); }
        catch (InvalidOperationException) { refused = true; }
        Check.True(refused, "and a refused send is thrown, so the outbox retries a security notice rather than losing it");
    }

    private static OutboxMessage Message(SignedInFromNewDevice raised) => new()
    {
        MessageId = Guid.NewGuid(),
        Type = nameof(SignedInFromNewDevice),
        Payload = JsonStore.WriteObject(raised),
        OccurredAt = raised.OccurredAt,
    };

    private static async Task Notice(SqliteHarness harness, SignedInFromNewDevice raised, Keyboard telegram, Mail mail)
    {
        await using var db = harness.NewContext();
        var handler = new NewDeviceSignInNotificationHandler(
            db, new INotificationSender[] { telegram, mail }, NullLogger<NewDeviceSignInNotificationHandler>.Instance);
        await handler.Handle(Message(raised), CancellationToken.None);
    }

    private static async Task Direct(SqliteHarness harness, SignedInFromNewDevice raised, Mail mail)
    {
        await using var db = harness.NewContext();
        var handler = new NewDeviceSignInEmailHandler(
            db, new INotificationSender[] { mail }, NullLogger<NewDeviceSignInEmailHandler>.Instance);
        await handler.Handle(Message(raised), CancellationToken.None);
    }

    private sealed class Keyboard : IActionableNotificationSender
    {
        public (string Address, string Subject, string Body)? Sent { get; private set; }
        public IReadOnlyList<NotificationAction>? Actions { get; private set; }

        public Channel Channel => Channel.Telegram;

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            Sent = (address, subject, body);
            return Task.FromResult(Result.Ok());
        }

        public Task<Result> Send(string address, string subject, string body,
            IReadOnlyList<NotificationAction> actions, CancellationToken ct)
        {
            Sent = (address, subject, body);
            Actions = actions;
            return Task.FromResult(Result.Ok());
        }
    }

    private sealed class Mail : INotificationSender
    {
        private readonly bool _fails;

        public Mail(bool fails = false) => _fails = fails;

        public (string Address, string Subject, string Body)? Sent { get; private set; }

        public Channel Channel => Channel.Email;

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            if (_fails)
                return Task.FromResult(Result.Fail(new Error("email.unreachable", "The mail server could not be reached.")));

            Sent = (address, subject, body);
            return Task.FromResult(Result.Ok());
        }
    }
}
