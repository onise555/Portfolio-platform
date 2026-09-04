namespace Folio.Application.Contracts;

/// <summary>
/// <paramref name="SecurityStamp"/> is what the cookie is stamped with, so that changing a
/// password can end the sessions that were signed in before it. The field existed on the
/// aggregate, was rotated correctly, and reached no cookie - see <c>SecurityStampValidation</c>.
/// </summary>
public sealed record SignedInUserDto(
    Guid Id, string Email, string DisplayName, string Role, Guid SecurityStamp);

/// <summary>
/// The options a browser needs, plus the handle that lets the server recognise the answer. The
/// options travel as JSON because they are a W3C structure the browser parses; re-modelling them
/// here would buy nothing but a second thing to keep in step with the specification.
/// </summary>
public sealed record CeremonyStartDto(Guid Handle, string OptionsJson);

public sealed record PasskeyDto(
    string CredentialId, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);
