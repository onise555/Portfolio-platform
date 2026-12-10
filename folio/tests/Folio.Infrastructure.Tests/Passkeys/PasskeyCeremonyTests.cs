using Fido2NetLib;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.Infrastructure.Passkeys;
using Folio.Infrastructure.Persistence.Repositories;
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

        await Lookup(harness, clock);
    }

    /// <summary>
    /// The one read both ends of a passkey rest on: sign-in finds the account by the credential,
    /// and enrolment asks that nobody holds it yet. It once named a property the model does not
    /// have (the column's name, PasskeysJson, rather than the field it maps) and threw on every
    /// call, so no passkey could be added or used; and it looked for the raw base64, which the
    /// JSON writes with '+' escaped, so a credential holding a '+' would never have been found.
    /// </summary>
    private static async Task Lookup(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Passkeys / an account is found by its credential, whatever the base64 holds");

        // 0xFB 0xEF 0xBE is "++++" in base64 and 0xFF 0xFF 0xFF is "////": the two characters a
        // serializer or a LIKE could treat as something other than themselves.
        byte[] plus = [0xFB, 0xEF, 0xBE, 0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70, 0x80, 0x90];
        byte[] slash = [0xFF, 0xFF, 0xFF, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09];
        byte[] key = [0x01, 0x02, 0x03];

        var holder = User.Register(EmailAddress.Create("passkey-holder@example.com").Value, "Holder", UserRole.Owner, clock).Value;
        Check.Ok(holder.AddPasskey(Passkey.Create(plus, key, 0, Guid.Empty, "Laptop", clock.UtcNow).Value), "a passkey whose id has a '+'");
        Check.Ok(holder.AddPasskey(Passkey.Create(slash, key, 0, Guid.Empty, "Phone", clock.UtcNow).Value), "and one whose id has a '/'");
        var other = User.Register(EmailAddress.Create("passkey-other@example.com").Value, "Other", UserRole.Owner, clock).Value;

        await using (var db = harness.NewContext())
        {
            db.Users.AddRange(holder, other);
            await db.SaveChangesAsync();
        }

        await using (var db = harness.NewContext())
        {
            var users = new UserRepository(db);
            Check.True((await users.ByPasskey(plus, default))?.Id == holder.Id, "the '+' credential finds its account");
            Check.True((await users.ByPasskey(slash, default))?.Id == holder.Id, "and so does the '/' one");
            Check.True(await users.ByPasskey([0xFB, 0xEF, 0xBE], default) is null,
                "the first bytes of a credential are not the credential");
            Check.True(await users.ByPasskey([0x09, 0x08, 0x07], default) is null, "an id nobody holds finds nobody");
            Check.True((await UserRepository.HoldingPasskey(db, plus, default)).Count == 1,
                "and enrolment sees the credential is taken");
        }
    }
}
