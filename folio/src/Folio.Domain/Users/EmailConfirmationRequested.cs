using Folio.Domain.Common;

namespace Folio.Domain.Users;

/// <summary>
/// Carries the plaintext link token to the address it proves, the way <see cref="PasswordResetRequested"/>
/// carries a reset link: short-lived, single use, and redacted from the outbox once handled.
/// <paramref name="Moving"/> is true when the address is new to the account, false when the
/// account is confirming the address it already has.
/// </summary>
public sealed record EmailConfirmationRequested(
    UserId UserId, string Email, string Token, DateTimeOffset ExpiresAt, bool Moving, DateTimeOffset OccurredAt) : IDomainEvent;
