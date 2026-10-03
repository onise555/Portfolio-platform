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

/// <summary>
/// One thing the reader of a notification can do about it from where they read it.
///
/// <para><see cref="Label"/> is what they see, already in their language; <see cref="Data"/> is
/// what comes back when they choose it, opaque to the channel and meaningful to whoever answers
/// the channel's webhook. SPEC 5's reason for choosing Telegram is exactly this: the buttons go
/// in the message, and feedback is moderated from a phone.</para>
/// </summary>
public sealed record NotificationAction(string Label, string Data);

/// <summary>
/// A sender whose channel can carry actions - buttons under the message rather than words in it.
///
/// <para>A second interface rather than a parameter on <see cref="INotificationSender.Send"/>,
/// because email and SMS have nowhere to put a button and should not have to pretend otherwise.
/// A handler offers the actions to a sender that can take them and the plain text to one that
/// cannot; nothing on the plain path changes.</para>
/// </summary>
public interface IActionableNotificationSender : INotificationSender
{
    Task<Result> Send(
        string address, string subject, string body,
        IReadOnlyList<NotificationAction> actions, CancellationToken ct);
}

/// <summary>
/// A sender that can be switched off by configuration, and says so.
///
/// <para>ADR-25 has every integration disable itself when its section is absent, and the email
/// sender does that by answering success - a notification routed to unconfigured SMTP is not a
/// failure the outbox should retry. That answer is right for a routed channel and wrong for a
/// fallback: when Telegram is down and the message is handed to email instead, "sent" has to
/// mean somebody will read it. This is how the handler tells the two apart without asking the
/// options of a sender it is not supposed to know the type of.</para>
/// </summary>
public interface IOptionalSender
{
    bool IsConfigured { get; }
}
