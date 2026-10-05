using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>
/// The bot behind the Telegram channel, as the owner's screens need it: who it is, and whether
/// Telegram knows where to deliver what the owner presses. Sending is the notification sender's
/// business; this is the setup around it.
/// </summary>
public interface ITelegramBot
{
    /// <summary>A bot token is set.</summary>
    bool IsConfigured { get; }

    /// <summary>A webhook secret is set, so the route that hears the bot is open (ADR-25).</summary>
    bool AcceptsWebhooks { get; }

    /// <summary>The bot's @username, which a t.me link names.</summary>
    Task<Result<string>> Username(CancellationToken ct);

    /// <summary>Telegram's own account of the webhook (getWebhookInfo), beside the address it should have.</summary>
    Task<Result<TelegramWebhookDto>> Webhook(CancellationToken ct);

    /// <summary>Points Telegram at this site's webhook with the configured secret (setWebhook), then reads it back.</summary>
    Task<Result<TelegramWebhookDto>> RegisterWebhook(CancellationToken ct);
}

/// <summary>Who asked for a link code and for which portfolio - and whether it ran out before it was used.</summary>
public sealed record TelegramLinkClaim(Guid OwnerId, Guid PortfolioId, bool Expired);

/// <summary>
/// The one-time codes a Telegram deep link carries. Issued to a signed-in owner, redeemed once by
/// the webhook; a redeemed or unknown code is null, and a code is spent even when it had expired,
/// so the same string can never be tried twice.
/// </summary>
public interface ITelegramLinkCodes
{
    Task<string> Issue(Guid ownerId, Guid portfolioId, DateTimeOffset expiresAt, CancellationToken ct);

    Task<TelegramLinkClaim?> Redeem(string code, CancellationToken ct);
}

/// <summary>Which integrations this server is configured for, read from its own settings. No secrets.</summary>
public interface IIntegrationStatus
{
    IntegrationsDto Read();
}
