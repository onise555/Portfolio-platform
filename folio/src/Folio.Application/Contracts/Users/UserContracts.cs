namespace Folio.Application.Contracts;

public sealed record UserDto(
    Guid Id, string Email, string DisplayName, string Role, string Status,
    DateTimeOffset RegisteredAt, string? SuspensionReason,
    // Recorded on every sign-in and read by nothing, so the one question an administrator
    // actually asks of a user list - is this account still in use? - had no answer.
    DateTimeOffset? LastSignInAt = null);
