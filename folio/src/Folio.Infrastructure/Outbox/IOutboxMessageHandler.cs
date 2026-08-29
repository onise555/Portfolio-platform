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
