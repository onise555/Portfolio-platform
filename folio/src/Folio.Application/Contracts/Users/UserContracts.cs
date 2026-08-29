namespace Folio.Application.Contracts;

public sealed record UserDto(
    Guid Id, string Email, string DisplayName, string Role, string Status,
    DateTimeOffset RegisteredAt, string? SuspensionReason);
