using Fido2NetLib;
using Folio.Domain.Users;
using Folio.Infrastructure.Passkeys;
using Folio.TestKit;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The ceremony's refusals, driven with a real Fido2 verifier and a challenge table on SQLite
/// (BUILD-PLAN C45). No authenticator is involved: each case is about what the server does with a
/// handle it does not know, a handle that went stale, or a response it cannot read or match.
/// </summary>
public static class PasskeyCeremonyTests
{
    public static async Task Run(SqliteHarness harness)
    {
        Check.Section("Passkeys / the ceremony's refusals");

        // Its own clock, so moving it past the challenge lifetime does not age every later suite.
        var clock = new FixedClock();
        var options = Options.Create(new PasskeyOptions { Origins = ["https://localhost"] });
        var fido2 = new Fido2(new Fido2Configuration
        {
            ServerDomain = options.Value.ServerDomain,
            ServerName = options.Value.ServerName,
            Origins = options.Value.Origins.ToHashSet(StringComparer.Ordinal),
        });

        await using var db = harness.NewContext();
        var ceremony = new PasskeyCeremony(db, fido2, options, clock);
        Func<byte[], Task<(User? User, Passkey? Passkey)>> nobody = _ => Task.FromResult<(User?, Passkey?)>((null, null));

        Check.Fails(await ceremony.CompleteAuthentication(Guid.NewGuid(), "{}", nobody, default),
            "passkey.challenge_unknown", "a handle that was never issued is refused");

        var stale = await ceremony.BeginAuthentication(default);
        clock.Advance(options.Value.ChallengeLifetime + TimeSpan.FromSeconds(1));
        Check.Fails(await ceremony.CompleteAuthentication(stale.Value.Handle, "{}", nobody, default),
            "passkey.challenge_expired", "a handle older than the challenge lifetime is refused");

        var registration = await ceremony.BeginRegistration(Some.User().Build(), default);
        Check.Fails(await ceremony.CompleteAuthentication(registration.Value.Handle, "{}", nobody, default),
            "passkey.challenge_unknown", "a registration challenge cannot complete a sign-in");

        var garbled = await ceremony.BeginAuthentication(default);
        Check.Fails(await ceremony.CompleteAuthentication(garbled.Value.Handle, "not json", nobody, default),
            "passkey.malformed", "a response that is not JSON cannot be read");

        var empty = await ceremony.BeginAuthentication(default);
        Check.Fails(await ceremony.CompleteAuthentication(empty.Value.Handle, "null", nobody, default),
            "passkey.malformed", "and an empty one is empty");

        var enrolment = await ceremony.BeginRegistration(Some.User().Build(), default);
        Check.Fails(await ceremony.CompleteRegistration(enrolment.Value.Handle, "null", default),
            "passkey.malformed", "the same for an attestation");

        const string unknownCredential =
            "{\"id\":\"AQIDBA\",\"rawId\":\"AQIDBA\",\"type\":\"public-key\",\"response\":{"
            + "\"authenticatorData\":\"AQIDBA\",\"signature\":\"AQIDBA\",\"clientDataJSON\":\"e30\",\"userHandle\":null}}";
        var unregistered = await ceremony.BeginAuthentication(default);
        var rejected = await ceremony.CompleteAuthentication(unregistered.Value.Handle, unknownCredential, nobody, default);
        Check.Fails(rejected, "passkey.rejected",
            $"a well-formed assertion from a credential no account holds is rejected ({rejected.Error.Message})");
    }
}
