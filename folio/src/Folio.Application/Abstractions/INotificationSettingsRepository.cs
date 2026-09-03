using Folio.Domain.Common;
using Folio.Domain.Notifications;

namespace Folio.Application.Abstractions;

public interface INotificationSettingsRepository
{
    Task<NotificationSettings?> ForPortfolio(PortfolioId portfolioId, CancellationToken ct);
    void Add(NotificationSettings settings);
}

/// <summary>
/// One channel's way out of the system.
///
/// <para>Delivery is attempted from an outbox handler, so a sender that throws is retried with
/// backoff and eventually parked - which is why a sender must not swallow its own failure. A
/// send that quietly did nothing would be recorded as delivered.</para>
/// </summary>
public interface INotificationSender
{
    Channel Channel { get; }

    /// <summary>
    /// <paramref name="address"/> is whatever that channel needs: a Telegram chat id, an email
    /// address, a phone number. Interpreted by the sender, opaque to the caller.
    /// </summary>
    Task<Result> Send(string address, string subject, string body, CancellationToken ct);
}
