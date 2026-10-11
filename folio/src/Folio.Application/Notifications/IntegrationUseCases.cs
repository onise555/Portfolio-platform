using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Notifications;

// The setup around the channels: connecting a Telegram chat without copying its id, pointing the
// bot's webhook at this site, saying which channels the server can send on, and handing a browser
// the key it subscribes to web push with.

/// <summary>Errors raised only here. Declared once so the two refusals that share a sentence share it exactly.</summary>
public static class IntegrationErrors
{
    public static readonly Error TelegramNotConfigured = new("telegram.not_configured", "No Telegram bot token is set.");

    public static readonly Error WebhookUnset = new("telegram.webhook_unset",
        "No Telegram webhook secret is set, so the bot cannot hear anything; set Telegram:WebhookSecret first.");

    public static readonly Error LinkUnknown = new("telegram.link_unknown",
        "That link is not one this bot issued, or it has already been used.");

    public static readonly Error LinkExpired = new("telegram.link_expired",
        "That link has run out; open a new one from the notification settings.");

    public static readonly Error PushKeyNotFound = new("webpush.key_not_found",
        "No VAPID key pair is set, so this server cannot send web push.");
}

/// <summary>
/// A t.me link that connects whichever chat opens it. The owner never sees a chat id: the code in
/// the link is redeemed by the webhook when the bot is started, and the chat that started it is
/// connected through <see cref="ConnectTelegramCommand"/> as the owner - the same use case the
/// settings screen runs, so the phone has no second way in. Ten minutes, once.
/// </summary>
public sealed record StartTelegramLinkCommand(Guid ActorId, Guid PortfolioId) : ICommand<TelegramLinkDto>;

/// <summary>Which channels this server can send on, for any signed-in owner. No secrets.</summary>
public sealed record GetIntegrationsQuery(Guid ActorId) : IQuery<IntegrationsDto>;

/// <summary>Telegram's own account of the webhook. The bot is the instance's, so this is an administrator's read.</summary>
public sealed record GetTelegramWebhookQuery(Guid ActorId) : IQuery<TelegramWebhookDto>;

/// <summary>setWebhook to this site's canonical address with the configured secret, then getWebhookInfo.</summary>
public sealed record RegisterTelegramWebhookCommand(Guid ActorId) : ICommand<TelegramWebhookDto>;

/// <summary>The VAPID public key. Anonymous: it is public by design, and a browser needs it before anything else.</summary>
public sealed record GetPushKeyQuery : IQuery<PushKeyDto>;

public sealed class StartTelegramLinkHandler : ICommandHandler<StartTelegramLinkCommand, TelegramLinkDto>
{
    /// <summary>Long enough to pick up the phone, short enough that a link left in a chat history is dead.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly IPortfolioRepository _portfolios;
    private readonly ITelegramBot _bot;
    private readonly ITelegramLinkCodes _codes;
    private readonly IDateTimeProvider _clock;

    public StartTelegramLinkHandler(
        IPortfolioRepository portfolios, ITelegramBot bot, ITelegramLinkCodes codes, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _bot = bot;
        _codes = codes;
        _clock = clock;
    }

    public async Task<Result<TelegramLinkDto>> Handle(StartTelegramLinkCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<TelegramLinkDto>.Fail(portfolio.Error);

        if (!_bot.IsConfigured) return Result<TelegramLinkDto>.Fail(IntegrationErrors.TelegramNotConfigured);

        // A link the webhook cannot hear would sit in the owner's chat doing nothing; refusing
        // here says why while the owner is still looking at the screen that can fix it.
        if (!_bot.AcceptsWebhooks) return Result<TelegramLinkDto>.Fail(IntegrationErrors.WebhookUnset);

        var bot = await _bot.Username(ct);
        if (bot.IsFailure) return Result<TelegramLinkDto>.Fail(bot.Error);

        var expires = _clock.UtcNow.Add(Lifetime);
        var code = await _codes.Issue(c.ActorId, portfolio.Value.Id.Value, expires, ct);

        return Result<TelegramLinkDto>.Ok(new TelegramLinkDto($"https://t.me/{bot.Value}?start={code}", bot.Value, expires));
    }
}

public sealed class GetIntegrationsHandler : IQueryHandler<GetIntegrationsQuery, IntegrationsDto>
{
    private readonly IUserRepository _users;
    private readonly IIntegrationStatus _status;

    public GetIntegrationsHandler(IUserRepository users, IIntegrationStatus status)
    {
        _users = users;
        _status = status;
    }

    public async Task<Result<IntegrationsDto>> Handle(GetIntegrationsQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveOwner(_users, q.ActorId, ct);
        return actor.IsFailure
            ? Result<IntegrationsDto>.Fail(actor.Error)
            : Result<IntegrationsDto>.Ok(_status.Read());
    }
}

public sealed class GetTelegramWebhookHandler : IQueryHandler<GetTelegramWebhookQuery, TelegramWebhookDto>
{
    private readonly IUserRepository _users;
    private readonly ITelegramBot _bot;

    public GetTelegramWebhookHandler(IUserRepository users, ITelegramBot bot)
    {
        _users = users;
        _bot = bot;
    }

    public async Task<Result<TelegramWebhookDto>> Handle(GetTelegramWebhookQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, q.ActorId, ct);
        if (actor.IsFailure) return Result<TelegramWebhookDto>.Fail(actor.Error);
        if (!_bot.IsConfigured) return Result<TelegramWebhookDto>.Fail(IntegrationErrors.TelegramNotConfigured);

        return await _bot.Webhook(ct);
    }
}

public sealed class RegisterTelegramWebhookHandler : ICommandHandler<RegisterTelegramWebhookCommand, TelegramWebhookDto>
{
    private readonly IUserRepository _users;
    private readonly ITelegramBot _bot;

    public RegisterTelegramWebhookHandler(IUserRepository users, ITelegramBot bot)
    {
        _users = users;
        _bot = bot;
    }

    public async Task<Result<TelegramWebhookDto>> Handle(RegisterTelegramWebhookCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<TelegramWebhookDto>.Fail(actor.Error);
        if (!_bot.IsConfigured) return Result<TelegramWebhookDto>.Fail(IntegrationErrors.TelegramNotConfigured);

        // Registering without a secret would hand Telegram a route that answers 404 to every
        // update - the webhook stays closed until the secret exists (ADR-25).
        if (!_bot.AcceptsWebhooks) return Result<TelegramWebhookDto>.Fail(IntegrationErrors.WebhookUnset);

        return await _bot.RegisterWebhook(ct);
    }
}

public sealed class GetPushKeyHandler : IQueryHandler<GetPushKeyQuery, PushKeyDto>
{
    private readonly IIntegrationStatus _status;

    public GetPushKeyHandler(IIntegrationStatus status) => _status = status;

    public Task<Result<PushKeyDto>> Handle(GetPushKeyQuery q, CancellationToken ct) =>
        Task.FromResult(_status.Read().WebPushPublicKey is { Length: > 0 } key
            ? Result<PushKeyDto>.Ok(new PushKeyDto(key))
            : Result<PushKeyDto>.Fail(IntegrationErrors.PushKeyNotFound));
}
