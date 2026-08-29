namespace Folio.Application.Contracts;

public sealed record OutboxMessageDto(
    long Sequence, Guid MessageId, string Type, string Payload,
    DateTimeOffset OccurredAt, DateTimeOffset? ProcessedAt, int Attempts, string? LastError);
