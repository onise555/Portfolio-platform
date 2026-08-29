namespace Folio.Domain.Common;

public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
