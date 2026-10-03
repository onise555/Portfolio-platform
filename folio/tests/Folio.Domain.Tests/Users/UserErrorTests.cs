using Folio.Domain.Users;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>The account's remaining stable error codes, each provoked once (BUILD-PLAN C45).</summary>
public static class UserErrorTests
{
    public static void Run()
    {
        Check.Section("Users / Error codes");

        Check.Fails(PasswordHash.FromHashed("short"), "user.password_hash", "a stored value too short to be a hash rejected");

        var clock = new FixedClock();
        var user = Some.User().On(clock).Build();
        Check.Fails(user.RecordSignIn(clock), "user.cannot_sign_in", "an account with no password cannot sign in");

        var publicKey = new byte[] { 1, 2, 3, 4 };
        for (var i = 0; i < User.MaxPasskeys; i++)
        {
            var key = Passkey.Create(new byte[] { (byte)(i + 1), 9 }, publicKey, 0, Guid.NewGuid(), $"key {i}", clock.UtcNow).Value;
            user.AddPasskey(key);
        }
        Check.True(user.Passkeys.Count == User.MaxPasskeys, "ten passkeys registered");
        var eleventh = Passkey.Create(new byte[] { 99, 9 }, publicKey, 0, Guid.NewGuid(), "key 11", clock.UtcNow).Value;
        Check.Fails(user.AddPasskey(eleventh), "passkey.limit", "an eleventh passkey rejected");

        var suspended = Some.User().On(clock).Build();
        Check.Ok(suspended.Suspend("left the team"), "an active account suspends");
        Check.Fails(suspended.AddPasskey(eleventh), "user.inactive", "a suspended account cannot register a passkey");
    }
}
