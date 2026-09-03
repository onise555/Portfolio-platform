using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Abstractions;

/// <summary>
/// The options a browser needs to start a ceremony, plus the handle that lets the server
/// recognise the answer. The options are opaque JSON here: they are a W3C structure the browser
/// parses, and re-modelling them in this layer would buy nothing but drift.
/// </summary>
public sealed record CeremonyStart(Guid Handle, string OptionsJson);

/// <summary>What a completed registration produced, ready for <see cref="Passkey.Create"/>.</summary>
public sealed record RegisteredCredential(
    byte[] CredentialId, byte[] PublicKey, uint SignCount, Guid AaGuid);

/// <summary>Which credential answered, and what its counter now reads.</summary>
public sealed record VerifiedAssertion(byte[] CredentialId, uint SignCount);

/// <summary>
/// The WebAuthn ceremonies, behind a port.
///
/// <para>The implementation is a vetted library rather than hand-written crypto: verifying an
/// assertion means checking a COSE-encoded signature over authenticator data and client data,
/// against a list of subtle rules about origin, relying-party hash, user presence and flags.
/// That is the kind of security-critical code where a plausible mistake is silent, and where the
/// right engineering decision is to use the implementation that many people have attacked.</para>
/// </summary>
public interface IPasskeyCeremony
{
    Task<Result<CeremonyStart>> BeginRegistration(User user, CancellationToken ct);

    Task<Result<RegisteredCredential>> CompleteRegistration(
        Guid handle, string responseJson, CancellationToken ct);

    /// <summary>
    /// Started without naming a user: with discoverable credentials the authenticator tells the
    /// server who it is, and asking first would let anyone probe which accounts exist.
    /// </summary>
    Task<Result<CeremonyStart>> BeginAuthentication(CancellationToken ct);

    Task<Result<VerifiedAssertion>> CompleteAuthentication(
        Guid handle, string responseJson, Func<byte[], Task<(User? User, Passkey? Passkey)>> lookup,
        CancellationToken ct);
}
