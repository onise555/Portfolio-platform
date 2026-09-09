namespace Folio.Infrastructure.Outbox;

/// <summary>
/// Delivers one outbox message to the outside world (email, Telegram, cache purge,
/// sitemap ping). Handlers must be idempotent: delivery is at-least-once, because the
/// message is marked processed only after a successful send.
/// </summary>
public interface IOutboxMessageHandler
{
    /// <summary>Event type name this handler reacts to, e.g. nameof(WorkItemPublished).</summary>
    string EventType { get; }

    Task Handle(OutboxMessage message, CancellationToken ct);
}

/// <summary>
/// Marks a handler whose message body is a secret, so the dispatcher clears the payload the
/// moment the message reaches a terminal state - delivered, or parked and finished retrying.
///
/// <para>Outbox rows are never deleted; they are marked <c>ProcessedAt</c> and kept, which is
/// what makes the outbox auditable. That is right for every message except one carrying a
/// credential. <c>PasswordResetRequested</c> holds the plaintext reset token, and the whole
/// reason <c>User</c> stores only a digest is that a reader of the database must not be able to
/// mint a reset - which the outbox row handed them anyway, permanently.</para>
///
/// <para>The consequence for delivery is deliberate. A redacted message cannot be retried, so
/// these are at-most-once while everything else is at-least-once: a second attempt would mean a
/// second working reset link, and a person whose email did not arrive loses one click rather
/// than an attacker gaining a token that outlives its own expiry.</para>
/// </summary>
public interface IRedactAfterHandling
{
}
