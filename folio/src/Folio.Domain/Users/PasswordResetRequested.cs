using Folio.Domain.Common;

namespace Folio.Domain.Users;

/// <summary>
/// Carries the plaintext token to whatever will deliver it. The message is short-lived by
/// design — the token expires in an hour — and the outbox row is deleted once processed.
/// </summary>
public sealed record PasswordResetRequested(
    UserId UserId, string Email, string Token, DateTimeOffset ExpiresAt, DateTimeOffset OccurredAt) : IDomainEvent;
