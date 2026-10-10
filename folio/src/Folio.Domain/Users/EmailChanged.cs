using Folio.Domain.Common;

namespace Folio.Domain.Users;

/// <summary>
/// The account moved from <paramref name="OldEmail"/> to <paramref name="NewEmail"/>. The old
/// address is told: if it was not its owner who moved it, that mailbox is the one place they will
/// still hear about it.
/// </summary>
public sealed record EmailChanged(UserId UserId, string OldEmail, string NewEmail, DateTimeOffset OccurredAt) : IDomainEvent;
