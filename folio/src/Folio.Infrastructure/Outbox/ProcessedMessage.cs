namespace Folio.Infrastructure.Outbox;

/// <summary>
/// One handler's record that it has already dealt with one message: the consumer half of the
/// outbox pattern, usually called the inbox.
///
/// <para>The outbox promises at-least-once, and the dispatcher makes good on that promise by
/// retrying a message whose handlers threw. What it cannot know on its own is which handlers
/// had already succeeded before one of them failed - so on the retry, all of them ran again.
/// Harmless for the two subscribers today (a redirect upsert and a cache eviction, both
/// naturally idempotent) and not harmless at all for the first one that sends an email.</para>
///
/// <para>Keyed by message <em>and</em> handler, because each handler succeeds or fails on its
/// own. A single "this message is done" flag would either re-run the ones that worked or skip
/// the one that did not.</para>
/// </summary>
public sealed class ProcessedMessage
{
    private ProcessedMessage() { }

    public ProcessedMessage(Guid messageId, string handler, DateTimeOffset processedAt)
    {
        MessageId = messageId;
        Handler = handler;
        ProcessedAt = processedAt;
    }

    public Guid MessageId { get; private set; }

    /// <summary>
    /// The handler's type name. Renaming a handler type therefore replays its history once -
    /// which is the safe direction to be wrong in, and the reason handlers should stay idempotent
    /// even with this table in place.
    /// </summary>
    public string Handler { get; private set; } = string.Empty;

    public DateTimeOffset ProcessedAt { get; private set; }
}
