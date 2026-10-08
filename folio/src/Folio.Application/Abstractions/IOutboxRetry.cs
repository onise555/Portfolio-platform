namespace Folio.Application.Abstractions;

/// <summary>
/// The one write on the outbox a person makes: sending a message round again.
///
/// <para>The dispatcher owns every other write, and the parked state was built to need a person
/// - "it will not be retried until somebody releases it" - with no way for that person to do it
/// short of a SQL client. Separate from <see cref="IOutboxReader"/> so the read side stays a read
/// side, and so the rules about which message may go again live in the use case rather than in
/// the storage that carries them out.</para>
/// </summary>
public interface IOutboxRetry
{
    /// <summary>
    /// Makes one message due now and reports what it found. Conditional on the state it read, so
    /// a message the dispatcher finished in the meantime is reported as processed rather than
    /// quietly put back in the queue.
    /// </summary>
    Task<OutboxRetryOutcome> Retry(Guid messageId, CancellationToken ct);
}

/// <summary>What a retry found, and so what it did.</summary>
public enum OutboxRetryOutcome
{
    /// <summary>No message carries that id.</summary>
    NotFound,

    /// <summary>Delivered already. Nothing to retry, and sending it again would send it twice.</summary>
    AlreadyProcessed,

    /// <summary>
    /// Parked, and its payload was cleared on parking because it carried a credential. There is
    /// nothing left to deliver; the event has to be raised afresh.
    /// </summary>
    Redacted,

    /// <summary>Parked, and now released: attempts back to zero and due on the next poll.</summary>
    Released,

    /// <summary>Still pending, waiting out a backoff, and now due on the next poll instead.</summary>
    MadeDue,
}
