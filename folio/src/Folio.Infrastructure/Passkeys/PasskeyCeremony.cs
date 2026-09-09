using System.Text.Json;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Passkeys;

public sealed class PasskeyOptions
{
    /// <summary>
    /// The relying-party id: the domain a credential is bound to. A passkey registered against
    /// one of these will not sign for any other origin, which is what makes it unphishable.
    /// </summary>
    public string ServerDomain { get; set; } = "localhost";

    public string ServerName { get; set; } = "Folio";

    /// <summary>
    /// Every origin the browser may send. Must be exact, including scheme and port: this is the
    /// value the assertion is checked against, and a wildcard here would undo the binding.
    ///
    /// <para>Empty by default, and it has to be. The default was <c>http://localhost:5000</c>, and
    /// the options binder <em>appends</em> to a collection rather than replacing it - so an
    /// operator setting this in production got their own origin <em>plus</em> localhost, with no
    /// way to remove it from configuration at all. A list the comment above calls exact was
    /// permanently inexact, and the one value nobody could take out was the one that does not
    /// belong on a server. The development origin now lives in appsettings.Development.json,
    /// where a development value belongs, and production must say what it is.</para>
    /// </summary>
    public string[] Origins { get; set; } = [];

    /// <summary>Long enough for a person to find their key, short enough not to be a replay window.</summary>
    public TimeSpan ChallengeLifetime { get; set; } = TimeSpan.FromMinutes(5);
}

/// <summary>
/// The WebAuthn ceremonies, over <c>Fido2NetLib</c>.
///
/// <para>This class is deliberately thin. Everything security-critical - the signature check, the
/// origin comparison, the flags, the attestation format - happens inside the library. What is
/// here is the part that is this system's own business: where the challenge is kept, how the
/// answer is matched back to it, and that a registration challenge cannot complete a sign-in.</para>
/// </summary>
public sealed class PasskeyCeremony : IPasskeyCeremony
{
    private const string Register = "register";
    private const string Authenticate = "authenticate";

    private readonly FolioDbContext _db;
    private readonly IFido2 _fido2;
    private readonly IOptions<PasskeyOptions> _options;
    private readonly IDateTimeProvider _clock;

    public PasskeyCeremony(
        FolioDbContext db, IFido2 fido2, IOptions<PasskeyOptions> options, IDateTimeProvider clock)
    {
        _db = db;
        _fido2 = fido2;
        _options = options;
        _clock = clock;
    }

    public async Task<Result<CeremonyStart>> BeginRegistration(User user, CancellationToken ct)
    {
        var options = _fido2.RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User
            {
                Id = user.Id.Value.ToByteArray(),
                Name = user.Email.Value,
                DisplayName = user.DisplayName,
            },

            // The authenticators already registered. Passing them stops a device enrolling twice
            // and presenting the user with a confusing second entry for the same key.
            ExcludeCredentials = user.Passkeys
                .Select(p => new PublicKeyCredentialDescriptor(p.CredentialId))
                .ToList(),

            AuthenticatorSelection = new AuthenticatorSelection
            {
                ResidentKey = ResidentKeyRequirement.Preferred,
                UserVerification = UserVerificationRequirement.Preferred,
            },

            AttestationPreference = AttestationConveyancePreference.None,
        });

        return await Store(user.Id.Value, Register, options.ToJson(), ct);
    }

    public async Task<Result<RegisteredCredential>> CompleteRegistration(
        Guid handle, string responseJson, CancellationToken ct)
    {
        var challenge = await Take(handle, Register, ct);
        if (challenge.IsFailure) return Result<RegisteredCredential>.Fail(challenge.Error);

        var original = CredentialCreateOptions.FromJson(challenge.Value.OptionsJson);

        AuthenticatorAttestationRawResponse? response;
        try
        {
            response = JsonSerializer.Deserialize<AuthenticatorAttestationRawResponse>(responseJson);
        }
        catch (JsonException)
        {
            return Result<RegisteredCredential>.Fail(
                new Error("passkey.malformed", "The authenticator's response could not be read."));
        }

        if (response is null)
            return Result<RegisteredCredential>.Fail(
                new Error("passkey.malformed", "The authenticator's response was empty."));

        try
        {
            var credential = await _fido2.MakeNewCredentialAsync(new MakeNewCredentialParams
            {
                AttestationResponse = response,
                OriginalOptions = original,

                // Uniqueness across the whole system, not just this user: one credential
                // answering for two accounts would make the sign-in lookup ambiguous.
                IsCredentialIdUniqueToUserCallback = async (args, token) =>
                    !await _db.Users.AnyAsync(
                        u => EF.Property<string>(u, "PasskeysJson")
                            .Contains(Convert.ToBase64String(args.CredentialId)), token),
            }, ct);

            return Result<RegisteredCredential>.Ok(new RegisteredCredential(
                credential.Id, credential.PublicKey, credential.SignCount, credential.AaGuid));
        }
        catch (Fido2VerificationException ex)
        {
            // The library refused it. Reported as a domain-shaped failure rather than thrown,
            // so the endpoint answers 400 with a code instead of 500 with a stack trace.
            return Result<RegisteredCredential>.Fail(
                new Error("passkey.rejected", $"The authenticator's response was rejected: {ex.Message}"));
        }
    }

    public async Task<Result<CeremonyStart>> BeginAuthentication(CancellationToken ct)
    {
        // No allowed-credential list: with discoverable credentials the authenticator says who it
        // is, and naming accounts here would let anyone probe which addresses are registered.
        var options = _fido2.GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = [],
            UserVerification = UserVerificationRequirement.Preferred,
        });

        return await Store(null, Authenticate, options.ToJson(), ct);
    }

    public async Task<Result<VerifiedAssertion>> CompleteAuthentication(
        Guid handle, string responseJson,
        Func<byte[], Task<(User? User, Passkey? Passkey)>> lookup, CancellationToken ct)
    {
        var challenge = await Take(handle, Authenticate, ct);
        if (challenge.IsFailure) return Result<VerifiedAssertion>.Fail(challenge.Error);

        var original = AssertionOptions.FromJson(challenge.Value.OptionsJson);

        AuthenticatorAssertionRawResponse? response;
        try
        {
            response = JsonSerializer.Deserialize<AuthenticatorAssertionRawResponse>(responseJson);
        }
        catch (JsonException)
        {
            return Result<VerifiedAssertion>.Fail(
                new Error("passkey.malformed", "The authenticator's response could not be read."));
        }

        if (response is null)
            return Result<VerifiedAssertion>.Fail(
                new Error("passkey.malformed", "The authenticator's response was empty."));

        var (user, passkey) = await lookup(response.RawId);

        // Deliberately the same error as a failed signature. Distinguishing "no such credential"
        // from "wrong signature" tells an attacker which credential ids are real.
        if (user is null || passkey is null)
            return Result<VerifiedAssertion>.Fail(
                new Error("passkey.rejected", "That passkey is not registered."));

        try
        {
            var verified = await _fido2.MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = response,
                OriginalOptions = original,
                StoredPublicKey = passkey.PublicKey,
                StoredSignatureCounter = passkey.SignCount,
                IsUserHandleOwnerOfCredentialIdCallback = (args, token) =>
                    Task.FromResult(args.UserHandle.SequenceEqual(user.Id.Value.ToByteArray())),
            }, ct);

            return Result<VerifiedAssertion>.Ok(new VerifiedAssertion(verified.CredentialId, verified.SignCount));
        }
        catch (Fido2VerificationException ex)
        {
            return Result<VerifiedAssertion>.Fail(
                new Error("passkey.rejected", $"The authenticator's response was rejected: {ex.Message}"));
        }
    }

    private async Task<Result<CeremonyStart>> Store(
        Guid? userId, string purpose, string optionsJson, CancellationToken ct)
    {
        var handle = Guid.NewGuid();

        _db.WebAuthnChallenges.Add(new WebAuthnChallenge(
            handle, userId, purpose, optionsJson, _clock.UtcNow.Add(_options.Value.ChallengeLifetime)));

        await _db.SaveChangesAsync(ct);
        return Result<CeremonyStart>.Ok(new CeremonyStart(handle, optionsJson));
    }

    /// <summary>
    /// Reads the challenge and deletes it in the same breath. One challenge answers one ceremony:
    /// leaving it behind would let a captured response be replayed until it expired.
    /// </summary>
    private async Task<Result<WebAuthnChallenge>> Take(Guid handle, string purpose, CancellationToken ct)
    {
        var challenge = await _db.WebAuthnChallenges.FirstOrDefaultAsync(c => c.Handle == handle, ct);

        if (challenge is null)
            return Result<WebAuthnChallenge>.Fail(
                new Error("passkey.challenge_unknown", "That ceremony was not started, or has already finished."));

        _db.WebAuthnChallenges.Remove(challenge);
        await _db.SaveChangesAsync(ct);

        if (challenge.ExpiresAt <= _clock.UtcNow)
            return Result<WebAuthnChallenge>.Fail(
                new Error("passkey.challenge_expired", "That ceremony took too long; start again."));

        // A registration challenge must not complete a sign-in, or a user could be talked into
        // registering a key and have that same exchange log an attacker in.
        if (!string.Equals(challenge.Purpose, purpose, StringComparison.Ordinal))
            return Result<WebAuthnChallenge>.Fail(
                new Error("passkey.challenge_unknown", "That ceremony was for something else."));

        return Result<WebAuthnChallenge>.Ok(challenge);
    }
}
