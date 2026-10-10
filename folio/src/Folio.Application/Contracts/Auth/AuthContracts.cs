namespace Folio.Application.Contracts;

/// <summary>
/// <paramref name="SecurityStamp"/> is what the cookie is stamped with, so that changing a
/// password can end the sessions that were signed in before it. The field existed on the
/// aggregate, was rotated correctly, and reached no cookie - see <c>SecurityStampValidation</c>.
/// </summary>
public sealed record SignedInUserDto(
    Guid Id, string Email, string DisplayName, string Role, Guid SecurityStamp)
{
    /// <summary>What a client is told about the account it just signed into. Everything else on
    /// this record is for the server: the stamp goes into the cookie and the role is re-read from
    /// the database on every request, so neither has a reason to cross the wire.</summary>
    public CurrentUserDto AsCurrentUser() => new(Id, DisplayName, Email);
}

/// <summary>
/// The signed-in account, as the client sees it - from sign-in and from <c>/auth/me</c> alike,
/// so a front end has one shape for "who am I" rather than two.
///
/// <para>Sign-in used to answer with <see cref="SignedInUserDto"/> whole, which put the security
/// stamp in the response body. The stamp is on the domain's own list of state that never leaves
/// the server - "a client that could read it could tell whether a password had just changed" -
/// and the rule that keeps that list honest checks projections in the application layer, where
/// the DTO was legitimately built for the cookie. It could not see the endpoint sending it on.
/// Declaring what each operation returns is what made the question get asked.</para>
/// </summary>
public sealed record CurrentUserDto(Guid UserId, string? DisplayName, string? Email);

/// <summary>
/// The options a browser needs, plus the handle that lets the server recognise the answer. The
/// options travel as JSON because they are a W3C structure the browser parses; re-modelling them
/// here would buy nothing but a second thing to keep in step with the specification.
/// </summary>
public sealed record CeremonyStartDto(Guid Handle, string OptionsJson);

/// <summary>
/// One place the account is signed in, as the account screen lists it: "iPhone · Safari",
/// "Tbilisi · 3 days ago". <paramref name="Class"/> is Phone, Tablet or Desktop, for the icon;
/// <paramref name="Country"/> is two letters for the client to name in its own language;
/// <paramref name="Current"/> marks the session this request came from.
/// </summary>
public sealed record SignInSessionDto(
    Guid Id, string Class, string Device, string? Browser, string? City, string? Country,
    DateTimeOffset StartedAt, DateTimeOffset LastSeenAt, bool Persistent, bool Current);

public sealed record PasskeyDto(
    string CredentialId, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

/// <summary>
/// Recovery codes in the clear, which is the only time they ever are. Shown once and stored as
/// digests, so the screen that receives this has to make the owner keep them before it moves on.
/// </summary>
public sealed record RecoveryCodesDto(IReadOnlyList<string> Codes);

/// <summary>Whether first-run setup is open: true only while no account exists at all.</summary>
public sealed record SetupStateDto(bool Open);
