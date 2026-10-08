namespace Folio.Application.Contracts;

public sealed record OutboxMessageDto(
    long Sequence, Guid MessageId, string Type, string Payload,
    DateTimeOffset OccurredAt, DateTimeOffset? ProcessedAt, int Attempts, string? LastError,
    // When it gave up (null unless parked) and when the dispatcher may try it next (null means
    // now). Without them a parked row and a row waiting out a backoff read the same in the list.
    DateTimeOffset? ParkedAt = null, DateTimeOffset? NextAttemptAt = null);
