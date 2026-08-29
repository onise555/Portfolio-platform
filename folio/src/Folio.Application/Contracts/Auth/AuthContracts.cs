namespace Folio.Application.Contracts;

public sealed record SignedInUserDto(Guid Id, string Email, string DisplayName, string Role);
