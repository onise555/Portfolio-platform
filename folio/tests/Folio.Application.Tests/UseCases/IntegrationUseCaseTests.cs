using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Notifications;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// The setup around the channels, through the handlers: a Telegram chat connected by a one-time
/// link instead of a pasted id, the bot's webhook kept to administrators and refused without a
/// secret, which channels the server can send on, and the push key handed to a browser.
/// </summary>
public static class IntegrationUseCaseTests
{
    public static async Task Run(TestWorld w)
    {
        Check.Section("Integrations / a Telegram chat connected by a link, not by an id");

        var admin = Some.User().WithEmail("integrations-admin@example.com").AsRole(UserRole.Administrator).Build();
        var owner = Some.User().WithEmail("integrations-owner@example.com").Build();
        w.Users.Items[admin.Id] = admin;
        w.Users.Items[owner.Id] = owner;
        var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("integrations-owner").Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;

        var bot = new Bot();
        var codes = new Codes(w.Clock);
        var start = new StartTelegramLinkHandler(w.Portfolios, bot, codes, w.Clock);

        Check.Fails(await start.Handle(new StartTelegramLinkCommand(admin.Id.Value, portfolio.Id.Value), default),
            "portfolio.forbidden", "somebody else's portfolio gets no link");

        bot.Configured = false;
        Check.Fails(await start.Handle(new StartTelegramLinkCommand(owner.Id.Value, portfolio.Id.Value), default),
            "telegram.not_configured", "without a bot token there is no bot to link to");
        bot.Configured = true;
        bot.Webhooks = false;
        Check.Fails(await start.Handle(new StartTelegramLinkCommand(owner.Id.Value, portfolio.Id.Value), default),
            "telegram.webhook_unset", "and without a webhook secret the bot could never hear the link, so none is made");
        bot.Webhooks = true;

        var link = await start.Handle(new StartTelegramLinkCommand(owner.Id.Value, portfolio.Id.Value), default);
        Check.True(link.IsSuccess && link.Value.Url.StartsWith("https://t.me/folio_bot?start=", StringComparison.Ordinal)
                   && link.Value.ExpiresAt == w.Clock.UtcNow.Add(StartTelegramLinkHandler.Lifetime),
            link.IsSuccess ? $"the link names the bot and carries a code, for ten minutes ({link.Value.Url})" : "a link is made");
        if (link.IsFailure) return;
        var code = link.Value.Url[(link.Value.Url.IndexOf('=') + 1)..];
        var claim = await codes.Redeem(code, default);
        Check.True(claim is { Expired: false } && claim.OwnerId == owner.Id.Value && claim.PortfolioId == portfolio.Id.Value,
            "and the code stands for this owner and this portfolio - what the webhook connects the chat to");

        Check.Section("Integrations / the bot's webhook is an administrator's");

        var read = new GetTelegramWebhookHandler(w.Users, bot);
        var register = new RegisterTelegramWebhookHandler(w.Users, bot);
        Check.Fails(await read.Handle(new GetTelegramWebhookQuery(owner.Id.Value), default),
            "user.forbidden", "an owner who is not an administrator cannot read the instance's bot");
        Check.True((await read.Handle(new GetTelegramWebhookQuery(admin.Id.Value), default)).IsSuccess, "an administrator can");

        bot.Webhooks = false;
        Check.Fails(await register.Handle(new RegisterTelegramWebhookCommand(admin.Id.Value), default),
            "telegram.webhook_unset", "registering without a secret would open a route that answers 404, so it is refused");
        bot.Webhooks = true;
        Check.True((await register.Handle(new RegisterTelegramWebhookCommand(admin.Id.Value), default)).IsSuccess && bot.Registered,
            "with one, the webhook is registered");

        Check.Section("Integrations / what the server can send on, and the push key");

        var status = new Status();
        Check.Fails(await new GetIntegrationsHandler(w.Users, status).Handle(new GetIntegrationsQuery(Guid.NewGuid()), default),
            "user.forbidden", "nobody the system knows reads nothing");
        Check.True((await new GetIntegrationsHandler(w.Users, status).Handle(new GetIntegrationsQuery(owner.Id.Value), default)).IsSuccess,
            "any signed-in owner reads which channels work, because their settings depend on it");

        Check.Fails(await new GetPushKeyHandler(status).Handle(new GetPushKeyQuery(), default),
            "webpush.key_not_found", "with no key pair there is no key to hand a browser");
        status.Key = "BPUBLIC";
        var key = await new GetPushKeyHandler(status).Handle(new GetPushKeyQuery(), default);
        Check.True(key.IsSuccess && key.Value.PublicKey == "BPUBLIC", "with one, the public half is handed out");
    }

    private sealed class Bot : ITelegramBot
    {
        public bool Configured { get; set; } = true;
        public bool Webhooks { get; set; } = true;
        public bool Registered { get; private set; }
        public bool IsConfigured => Configured;
        public bool AcceptsWebhooks => Webhooks;
        public Task<Result<string>> Username(CancellationToken ct) => Task.FromResult(Result<string>.Ok("folio_bot"));

        public Task<Result<TelegramWebhookDto>> Webhook(CancellationToken ct) =>
            Task.FromResult(Result<TelegramWebhookDto>.Ok(new TelegramWebhookDto(
                "https://folio.example/api/v1/telegram/webhook", Registered ? "https://folio.example/api/v1/telegram/webhook" : null,
                Webhooks, 0, null, null)));

        public Task<Result<TelegramWebhookDto>> RegisterWebhook(CancellationToken ct)
        {
            Registered = true;
            return Webhook(ct);
        }
    }

    private sealed class Codes : ITelegramLinkCodes
    {
        private readonly IDateTimeProvider _clock;
        private readonly Dictionary<string, (Guid Owner, Guid Portfolio, DateTimeOffset Expires)> _issued = new();

        public Codes(IDateTimeProvider clock) => _clock = clock;

        public Task<string> Issue(Guid ownerId, Guid portfolioId, DateTimeOffset expiresAt, CancellationToken ct)
        {
            var code = Guid.NewGuid().ToString("N");
            _issued[code] = (ownerId, portfolioId, expiresAt);
            return Task.FromResult(code);
        }

        public Task<TelegramLinkClaim?> Redeem(string code, CancellationToken ct)
        {
            if (!_issued.Remove(code, out var row)) return Task.FromResult<TelegramLinkClaim?>(null);
            return Task.FromResult<TelegramLinkClaim?>(new TelegramLinkClaim(row.Owner, row.Portfolio, row.Expires <= _clock.UtcNow));
        }
    }

    private sealed class Status : IIntegrationStatus
    {
        public string? Key { get; set; }
        public IntegrationsDto Read() => new(new[] { new ChannelStatusDto("Email", true) }, true, false, Key);
    }
}
