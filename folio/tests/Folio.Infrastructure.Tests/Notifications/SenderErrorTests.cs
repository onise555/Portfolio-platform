using System.Net;
using Folio.Infrastructure.Notifications;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// Every refusal the four real senders can answer with, provoked against a wire that is a script
/// rather than a network (BUILD-PLAN C45). The one exception is SMTP, which has no seam: it is
/// pointed at a port on the loopback that nothing listens on, which refuses the connection at once.
/// </summary>
public static class SenderErrorTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Notifications / what each sender says when it cannot send");

        await using var db = harness.NewContext();

        var email = new EmailSender(db,
            Options.Create(new EmailOptions { Host = "127.0.0.1", Port = 1, From = "noreply@example.com", UseStartTls = false }),
            clock, NullLogger<EmailSender>.Instance);
        Check.Fails(await email.Send("  ", "Subject", "Body", default), "email.no_address", "mail to nobody is refused");
        Check.Fails(await email.Send("someone@example.com", "Subject", "Body", default),
            "email.send_failed", "a relay that refuses the connection is a failed send, which the outbox may retry");

        var sms = new SmsSender(new HttpClient(new Scripted(HttpStatusCode.OK)), Options.Create(new SmsOptions()), NullLogger<SmsSender>.Instance);
        Check.Fails(await sms.Send("+995555123456", "Subject", "Body", default), "sms.not_configured", "SMS without an account is refused");
        var smsOptions = Options.Create(new SmsOptions { AccountSid = "AC1", AuthToken = "t", FromNumber = "+15550000000" });
        Check.Fails(await new SmsSender(new HttpClient(new Scripted(HttpStatusCode.OK)), smsOptions, NullLogger<SmsSender>.Instance)
                .Send(" ", "Subject", "Body", default),
            "sms.no_number", "SMS to no number is refused");
        Check.Fails(await new SmsSender(new HttpClient(new Scripted(HttpStatusCode.BadGateway)), smsOptions, NullLogger<SmsSender>.Instance)
                .Send("+995555123456", "Subject", "Body", default),
            "sms.send_failed", "a gateway that answers 502 is a failed send");
        Check.Fails(await new SmsSender(new HttpClient(new Scripted(null)), smsOptions, NullLogger<SmsSender>.Instance)
                .Send("+995555123456", "Subject", "Body", default),
            "sms.unreachable", "a gateway that cannot be reached says so, and does not throw");

        // Web push needs a subscription the settings hold, with keys a browser could have sent,
        // before a failure on the wire is the push service's rather than ours.
        var (vapidPublic, vapidPrivate) = WebPushTests.NewVapidPair();
        const string endpoint = "https://push.example/sender-errors";
        await SeedSubscription(harness, clock, endpoint);

        var push = new WebPushSender(new HttpClient(new Scripted(HttpStatusCode.Created)), Options.Create(new WebPushOptions()), db, clock, NullLogger<WebPushSender>.Instance);
        Check.Fails(await push.Send(endpoint, "Subject", "Body", default),
            "webpush.not_configured", "push without a VAPID pair is refused");
        var pushOptions = Options.Create(new WebPushOptions { PublicKey = vapidPublic, PrivateKey = vapidPrivate });
        Check.Fails(await new WebPushSender(new HttpClient(new Scripted(HttpStatusCode.Created)), pushOptions, db, clock, NullLogger<WebPushSender>.Instance)
                .Send("", "Subject", "Body", default),
            "webpush.no_subscription", "push to no subscription is refused");
        Check.Fails(await new WebPushSender(new HttpClient(new Scripted(HttpStatusCode.Created)),
                    Options.Create(new WebPushOptions { PublicKey = "pub", PrivateKey = "priv" }), db, clock, NullLogger<WebPushSender>.Instance)
                .Send(endpoint, "Subject", "Body", default),
            "webpush.keys_invalid", "keys that are not a P-256 pair are refused before anything is signed");
        Check.Fails(await new WebPushSender(new HttpClient(new Scripted(HttpStatusCode.TooManyRequests)), pushOptions, db, clock, NullLogger<WebPushSender>.Instance)
                .Send(endpoint, "Subject", "Body", default),
            "webpush.send_failed", "a push service that answers 429 is a failed send");
        Check.Fails(await new WebPushSender(new HttpClient(new Scripted(null)), pushOptions, db, clock, NullLogger<WebPushSender>.Instance)
                .Send(endpoint, "Subject", "Body", default),
            "webpush.unreachable", "a push service that cannot be reached says so");

        var noToken = new TelegramClient(new HttpClient(new Scripted(HttpStatusCode.OK)),
            Options.Create(new TelegramOptions()), NullLogger<TelegramClient>.Instance);
        Check.Fails(await noToken.SendMessage("42", "hi", null, default), "telegram.not_configured", "a client with no bot token refuses to call");
        Check.Fails(await new TelegramSender(noToken, NullLogger<TelegramSender>.Instance).Send("42", "Subject", "Body", default),
            "telegram.not_configured", "and the sender in front of it says the same");
        var withToken = Options.Create(new TelegramOptions { BotToken = "token" });
        var refused = new TelegramClient(new HttpClient(new Scripted(HttpStatusCode.Forbidden)), withToken, NullLogger<TelegramClient>.Instance);
        Check.Fails(await new TelegramSender(refused, NullLogger<TelegramSender>.Instance).Send("  ", "Subject", "Body", default),
            "telegram.no_chat", "a portfolio with no chat id cannot be messaged");
        Check.Fails(await refused.SendMessage("42", "hi", null, default), "telegram.send_failed", "Telegram answering 403 is a failed send");

        // The circuit open after repeated failures: the resilience pipeline refuses the call
        // without making it, with its own exception - which slipped past every sender's catch, and
        // made the admin's webhook status answer 500 while the Telegram stub was down (API sweep).
        var circuitOpen = new TelegramClient(new HttpClient(new Refusing()), withToken, NullLogger<TelegramClient>.Instance);
        Check.Fails(await circuitOpen.GetWebhookInfo(default), "telegram.unreachable",
            "an open circuit is Telegram unreachable, said rather than thrown");
        Check.Fails(await new SmsSender(new HttpClient(new Refusing()), smsOptions, NullLogger<SmsSender>.Instance)
                .Send("+995555123456", "Subject", "Body", default),
            "sms.unreachable", "and the SMS gateway's");
        Check.Fails(await new WebPushSender(new HttpClient(new Refusing()), pushOptions, db, clock, NullLogger<WebPushSender>.Instance)
                .Send(endpoint, "Subject", "Body", default),
            "webpush.unreachable", "and the push service's");

        Check.Section("Notifications / the webhook gates name why a route is closed");

        Check.True(OpsWebhookGate.NotConfigured.Code == "ops.webhook_not_found",
            "a build-failed delivery with no ops secret configured answers ops.webhook_not_found");
        Check.True(TelegramWebhookGate.NotConfigured.Code == "telegram.webhook_not_found",
            "a Telegram update with no webhook secret configured answers telegram.webhook_not_found");
    }

    private static async Task SeedSubscription(SqliteHarness harness, FixedClock clock, string endpoint)
    {
        await using var db = harness.NewContext();
        using var browser = System.Security.Cryptography.ECDiffieHellman.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var p = browser.ExportParameters(false);
        var key = new byte[65];
        key[0] = 0x04;
        p.Q.X!.CopyTo(key, 1);
        p.Q.Y!.CopyTo(key, 33);

        var settings = Domain.Notifications.NotificationSettings.Create(Domain.Common.PortfolioId.New()).Value;
        Check.Ok(settings.AddPushSubscription(endpoint, Base64Url.Encode(key),
                Base64Url.Encode(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)), clock),
            "a browser subscribes, so the push refusals below are the wire's");
        db.NotificationSettings.Add(settings);
        await db.SaveChangesAsync();
    }

    /// <summary>A wire that answers one status, or, given none, cannot be reached at all.</summary>
    /// <summary>What the resilience pipeline throws when its circuit is open: the call is never made.</summary>
    private sealed class Refusing : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new Polly.CircuitBreaker.BrokenCircuitException("The circuit is now open and is not allowing calls.");
    }

    private sealed class Scripted : HttpMessageHandler
    {
        private readonly HttpStatusCode? _status;

        public Scripted(HttpStatusCode? status) => _status = status;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _status is { } status
                ? Task.FromResult(new HttpResponseMessage(status))
                : throw new HttpRequestException("No route to host.");
    }
}
