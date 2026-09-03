namespace Folio.Application.Contracts;

public sealed record SignedInUserDto(Guid Id, string Email, string DisplayName, string Role);

/// <summary>
/// The options a browser needs, plus the handle that lets the server recognise the answer. The
/// options travel as JSON because they are a W3C structure the browser parses; re-modelling them
/// here would buy nothing but a second thing to keep in step with the specification.
/// </summary>
public sealed record CeremonyStartDto(Guid Handle, string OptionsJson);

public sealed record PasskeyDto(
    string CredentialId, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);
