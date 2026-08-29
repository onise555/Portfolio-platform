using Folio.Domain.Common;

namespace Folio.Domain.Users;

public sealed record UserRegistered(UserId UserId, DateTimeOffset OccurredAt) : IDomainEvent;
