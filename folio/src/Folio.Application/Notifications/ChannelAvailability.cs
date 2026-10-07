using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;

namespace Folio.Application.Notifications;

/// <summary>
/// Whether this server can send on a channel at all, and if not, a refusal that says which and
/// what to set.
///
/// <para>One code per channel, because the remedy differs per channel and a client shows it: an
/// SMTP host is not a bot token is not a VAPID key. Asked before anything is queued, because the
/// email sender answers success when it is not configured (ADR-25) - right for a routed notice
/// nobody set up, wrong for a message somebody is waiting to receive.</para>
/// </summary>
public static class ChannelAvailability
{
    public static Result Require(IIntegrationStatus integrations, Channel channel)
    {
        var configured = integrations.Read().Channels
            .Any(c => c.Configured && string.Equals(c.Channel, channel.ToString(), StringComparison.Ordinal));

        if (configured) return Result.Ok();

        return Result.Fail(channel switch
        {
            Channel.Email => new Error("notification.email_not_configured",
                "Email is not configured on this server; set the Email section (an SMTP host and a sender)."),
            Channel.Telegram => new Error("notification.telegram_not_configured",
                "Telegram is not configured on this server; set Telegram:BotToken."),
            Channel.Sms => new Error("notification.sms_not_configured",
                "SMS is not configured on this server; set the Sms section (AccountSid, AuthToken, FromNumber)."),
            _ => new Error("notification.webpush_not_configured",
                "Web push is not configured on this server; set WebPush:PublicKey, PrivateKey and Subject."),
        });
    }
}
