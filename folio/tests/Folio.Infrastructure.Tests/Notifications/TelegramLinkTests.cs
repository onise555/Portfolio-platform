using System.Net;
using System.Text;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Site;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Passkeys;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The setup around the Telegram channel: the one-time codes a t.me link carries, the bot's
/// webhook pointed at the canonical host and nowhere else, the Bot API answers read back, and the
/// no-secrets account of what the server can send on.
/// </summary>
public static class TelegramLinkTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        await Codes(harness, clock);
        await Webhook(clock);
        await ClientReadsAnswers();
        Status();
    }

    private static async Task Codes(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Telegram / a link code is spent once, and only as a link code");

        var owner = Guid.NewGuid();
        var portfolio = Guid.NewGuid();

        string code;
        await using (var db = harness.NewContext())
            code = await new TelegramLinkCodes(db, clock).Issue(owner, portfolio, clock.UtcNow.AddMinutes(10), default);

        Check.True(code.Length == 32 && code.All(Uri.IsHexDigit),
            $"the code is 32 hex characters, which a t.me start parameter carries ({code.Length})");

        await using (var db = harness.NewContext())
        {
            var codes = new TelegramLinkCodes(db, clock);
            var claim = await codes.Redeem(code, default);
            Check.True(claim is { Expired: false } && claim.OwnerId == owner && claim.PortfolioId == portfolio,
                "redeemed, it names who asked and for which portfolio");
            Check.True(await codes.Redeem(code, default) is null, "and the same code a second time is nothing");
        }

        await using (var db = harness.NewContext())
        {
            var late = await new TelegramLinkCodes(db, clock).Issue(owner, portfolio, clock.UtcNow.AddMinutes(-1), default);
            var claim = await new TelegramLinkCodes(db, clock).Redeem(late, default);
            Check.True(claim is { Expired: true }, "a code redeemed after it ran out says so");
            Check.True(await new TelegramLinkCodes(db, clock).Redeem(late, default) is null, "and is spent all the same");
        }

        await using (var db = harness.NewContext())
        {
            // A passkey ceremony's handle, presented as a link code: it must find nothing and
            // leave the ceremony alone, or the link route would be a way to cancel sign-ins.
            var handle = Guid.NewGuid();
            db.WebAuthnChallenges.Add(new WebAuthnChallenge(handle, owner, "authenticate", "{}", clock.UtcNow.AddMinutes(5)));
            await db.SaveChangesAsync();

            Check.True(await new TelegramLinkCodes(db, clock).Redeem(handle.ToString("N"), default) is null,
                "a passkey challenge is not a link code");
            Check.True(await db.WebAuthnChallenges.AnyAsync(c => c.Handle == handle),
                "and trying it does not consume the ceremony");
            Check.True(await new TelegramLinkCodes(db, clock).Redeem("not a code", default) is null,
                "and text that is not a code at all is nothing");
        }
    }

    private static async Task Webhook(FixedClock clock)
    {
        Check.Section("Telegram / the webhook goes to the canonical host, with the secret");

        // A harness of its own: the shared one has site settings other sections wrote.
        using var harness = new SqliteHarness();
        var client = new Notebook();
        var options = Options.Create(new TelegramOptions { BotToken = "t", WebhookSecret = "the-secret" });

        await using (var db = harness.NewContext())
        {
            var bot = new TelegramBot(client, options, db);
            Check.True(bot.IsConfigured && bot.AcceptsWebhooks, "a bot with a token and a secret is set up");
            Check.Fails(await bot.RegisterWebhook(default), "telegram.webhook_host",
                "with no canonical host there is no public address to register, and none is guessed");
            Check.True(client.Webhooks.Count == 0, "so Telegram is not called");
        }

        await using (var db = harness.NewContext())
        {
            var settings = SiteSettings.Create(PortfolioId.New(), "Folio").Value;
            settings.UpdateIndexing(RobotsPolicy.Allow, true, "folio.example");
            db.SiteSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var registered = await new TelegramBot(client, options, db).RegisterWebhook(default);
            Check.True(client.Webhooks.Count == 1 && client.Webhooks[0] == ("https://folio.example/api/v1/telegram/webhook", "the-secret"),
                "setWebhook is called with https://{canonical host}/api/v1/telegram/webhook and the configured secret");
            Check.True(registered.IsSuccess && registered.Value.RegisteredUrl == registered.Value.ExpectedUrl
                       && registered.Value.SecretSet,
                "and the answer is Telegram's own account, read back: registered where it should be");
        }
    }

    private static async Task ClientReadsAnswers()
    {
        Check.Section("Telegram / what the Bot API answers is read, not assumed");

        var token = Options.Create(new TelegramOptions { BotToken = "t" });

        var me = new TelegramClient(new HttpClient(new Json("""{"ok":true,"result":{"id":1,"is_bot":true,"username":"folio_bot"}}""")),
            token, NullLogger<TelegramClient>.Instance);
        var name = await me.GetMe(default);
        Check.True(name.IsSuccess && name.Value == "folio_bot", "getMe gives the bot's username");

        var named = new TelegramClient(new HttpClient(new Json("{}")),
            Options.Create(new TelegramOptions { BotToken = "t", BotUsername = "@configured_bot" }), NullLogger<TelegramClient>.Instance);
        Check.True((await named.GetMe(default)).Value == "configured_bot", "a configured username is used as it is, without the @ and without a call");

        var bare = new TelegramClient(new HttpClient(new Json("""{"ok":true,"result":{"id":1}}""")), token, NullLogger<TelegramClient>.Instance);
        Check.Fails(await bare.GetMe(default), "telegram.send_failed", "an answer without a username is not a name");

        var info = new TelegramClient(new HttpClient(new Json(
                """{"ok":true,"result":{"url":"https://folio.example/api/v1/telegram/webhook","has_custom_certificate":false,"pending_update_count":3,"last_error_date":1700000000,"last_error_message":"Wrong response from the webhook: 404 Not Found"}}""")),
            token, NullLogger<TelegramClient>.Instance);
        var read = await info.GetWebhookInfo(default);
        Check.True(read.IsSuccess && read.Value.Url == "https://folio.example/api/v1/telegram/webhook"
                   && read.Value.PendingUpdateCount == 3
                   && read.Value.LastErrorMessage!.Contains("404", StringComparison.Ordinal)
                   && read.Value.LastErrorDate == DateTimeOffset.FromUnixTimeSeconds(1700000000),
            "getWebhookInfo gives the address, the backlog and the last error with its time");

        var none = new TelegramClient(new HttpClient(new Json("""{"ok":true,"result":{"url":"","pending_update_count":0}}""")), token, NullLogger<TelegramClient>.Instance);
        Check.True((await none.GetWebhookInfo(default)).Value.Url is null, "an empty address reads as none registered");
    }

    private static void Status()
    {
        Check.Section("Integrations / what the server can send on, and no secret");

        var senders = new SenderStub[] { new(Channel.Email, true), new(Channel.Telegram, false) };
        var status = new IntegrationStatus(senders,
            Options.Create(new TelegramOptions { WebhookSecret = "s" }),
            Options.Create(new OpsOptions()),
            Options.Create(new WebPushOptions { PublicKey = "BPUB", PrivateKey = "never-shown" })).Read();

        Check.True(status.Channels.Single(c => c.Channel == "Email").Configured
                   && !status.Channels.Single(c => c.Channel == "Telegram").Configured
                   && !status.Channels.Single(c => c.Channel == "Sms").Configured,
            "each channel is configured or not, and one with no sender at all is not");
        Check.True(status.TelegramWebhookSecretSet && !status.OpsWebhookSecretSet,
            "the two webhook secrets are reported as set or not");
        Check.True(status.WebPushPublicKey == "BPUB", "the push key handed out is the public half");
        Check.True(!System.Text.Json.JsonSerializer.Serialize(status).Contains("never-shown", StringComparison.Ordinal),
            "and the private half is nowhere in the answer");
    }

    private sealed class SenderStub : Application.Abstractions.INotificationSender, Application.Abstractions.IOptionalSender
    {
        public SenderStub(Channel channel, bool configured) { Channel = channel; IsConfigured = configured; }
        public Channel Channel { get; }
        public bool IsConfigured { get; }
        public Task<Result> Send(string address, string subject, string body, CancellationToken ct) => Task.FromResult(Result.Ok());
    }

    /// <summary>A Bot API that answers every call with the same JSON.</summary>
    private sealed class Json : HttpMessageHandler
    {
        private readonly string _body;
        public Json(string body) => _body = body;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_body, Encoding.UTF8, "application/json") });
    }

    /// <summary>Telegram as a notebook for the setup calls.</summary>
    private sealed class Notebook : ITelegramClient
    {
        public List<(string Url, string Secret)> Webhooks { get; } = new();
        public bool IsConfigured => true;
        public Task<Result> SendMessage(string chatId, string html, TelegramReplyMarkup? markup, CancellationToken ct) => Task.FromResult(Result.Ok());
        public Task<Result> AnswerCallbackQuery(string callbackQueryId, string? text, CancellationToken ct) => Task.FromResult(Result.Ok());
        public Task<Result> EditMessageText(string chatId, long messageId, string html, CancellationToken ct) => Task.FromResult(Result.Ok());
        public Task<Result<string>> GetMe(CancellationToken ct) => Task.FromResult(Result<string>.Ok("folio_bot"));

        public Task<Result> SetWebhook(string url, string secretToken, CancellationToken ct)
        {
            Webhooks.Add((url, secretToken));
            return Task.FromResult(Result.Ok());
        }

        public Task<Result<TelegramWebhookInfo>> GetWebhookInfo(CancellationToken ct) =>
            Task.FromResult(Result<TelegramWebhookInfo>.Ok(new TelegramWebhookInfo(Webhooks.Count == 0 ? null : Webhooks[^1].Url, 0, null, null)));
    }
}
