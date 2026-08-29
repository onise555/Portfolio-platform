namespace Folio.Application.Contracts;

public sealed record AuditEntryDto(
    long Sequence, Guid? ActorId, string Action, string EntityType, string EntityId,
    string? ChangedProperties, DateTimeOffset At);
