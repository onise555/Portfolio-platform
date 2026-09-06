namespace Folio.Infrastructure.Outbox;

/// <summary>
/// One domain event, persisted in the same transaction as the state change that raised it.
/// </summary>
public sealed class OutboxMessage
{
    /// <summary>
    /// Provider-generated monotonic key and the dispatch order. A timestamp is the wrong
    /// ordering key for an outbox: two events raised in the same millisecond would have an
    /// undefined order, and clock adjustments can move time backwards. A sequence cannot tie.
    /// </summary>
    public long Sequence { get; set; }

    /// <summary>Stable identity carried to handlers, so redelivery is detectable downstream.</summary>
    public Guid MessageId { get; set; } = Guid.NewGuid();

    public string Type { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    /// <summary>When the domain raised it (always UTC). Informational — never an ordering key.</summary>
    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }

    /// <summary>
    /// Which process is working on this row, and until when.
    ///
    /// <para>The dispatcher guarded itself with a <c>static SemaphoreSlim</c>, which is a promise
    /// about one process and says nothing about two. A second replica read the same unprocessed
    /// rows and delivered every one of them twice. The Inbox catches that on the consuming side -
    /// <c>ProcessedMessages</c> is keyed on message and handler - but an outbound effect, an email
    /// sent or a Telegram note posted, has already left by then.</para>
    ///
    /// <para><see cref="ClaimedUntil"/> rather than a boolean, because a process that dies holding
    /// a claim must not hold it forever: the lease simply expires and the row becomes available
    /// again. That is also why the claim is taken by a conditional UPDATE rather than by reading
    /// and then writing - the condition is what makes it atomic, on every provider, without a
    /// lock hint that only one of them understands.</para>
    /// </summary>
    public string? ClaimedBy { get; set; }

    public DateTimeOffset? ClaimedUntil { get; set; }

    /// <summary>Failed delivery attempts. Parked once it reaches the configured maximum.</summary>
    public int Attempts { get; set; }

    public string? LastError { get; set; }

    /// <summary>
    /// The earliest this may be tried again. Null means now. Set on failure so a retry waits
    /// rather than firing on the next poll, which is what turned five attempts into fifty
    /// seconds of tolerance for a downstream that was merely restarting.
    /// </summary>
    public DateTimeOffset? NextAttemptAt { get; set; }

    /// <summary>
    /// When the message gave up. A parked row is not pending and not processed - it is the one
    /// state that needs a person, and without a field for it a parked row simply vanished from
    /// the pending filter and was never seen again.
    /// </summary>
    public DateTimeOffset? ParkedAt { get; set; }

    public bool IsPending => ProcessedAt is null && ParkedAt is null;

    public bool IsParked => ParkedAt is not null;
}
