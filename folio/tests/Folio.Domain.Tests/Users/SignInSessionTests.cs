using Folio.Domain.Common;
using Folio.Domain.Users;
using Folio.Domain.Visits;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class SignInSessionTests
{
    public static void Run()
    {
        Devices();
        Lifecycle();
        Places();
        AccountDates();
    }

    private static void Devices()
    {
        Check.Section("Sign-in sessions / the device, in three coarse words");

        var cases = new (string Agent, DeviceClass Class, string Device, string? Browser)[]
        {
            ("Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1",
                DeviceClass.Phone, "iPhone", "Safari"),
            ("Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/126.0.6478.54 Mobile/15E148 Safari/604.1",
                DeviceClass.Phone, "iPhone", "Chrome"),
            ("Mozilla/5.0 (iPad; CPU OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1",
                DeviceClass.Tablet, "iPad", "Safari"),
            ("Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Mobile Safari/537.36",
                DeviceClass.Phone, "Android phone", "Chrome"),
            ("Mozilla/5.0 (Linux; Android 14; SM-X710) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36",
                DeviceClass.Tablet, "Android tablet", "Chrome"),
            ("Mozilla/5.0 (Linux; Android 14; SM-S921B) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/25.0 Chrome/121.0.0.0 Mobile Safari/537.36",
                DeviceClass.Phone, "Android phone", "Samsung Internet"),
            ("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36 Edg/126.0.2592.68",
                DeviceClass.Desktop, "Windows PC", "Edge"),
            ("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36 OPR/111.0.0.0",
                DeviceClass.Desktop, "Windows PC", "Opera"),
            ("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36",
                DeviceClass.Desktop, "Windows PC", "Chrome"),
            ("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Safari/605.1.15",
                DeviceClass.Desktop, "Mac", "Safari"),
            ("Mozilla/5.0 (X11; Linux x86_64; rv:127.0) Gecko/20100101 Firefox/127.0",
                DeviceClass.Desktop, "Linux PC", "Firefox"),
            ("Mozilla/5.0 (X11; CrOS x86_64 14541.0.0) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36",
                DeviceClass.Desktop, "Chromebook", "Chrome"),
            ("curl/8.7.1", DeviceClass.Desktop, SignInDevice.UnknownDevice, null),
            ("", DeviceClass.Desktop, SignInDevice.UnknownDevice, null),
        };

        foreach (var (agent, cls, device, browser) in cases)
        {
            var d = SignInDevice.FromUserAgent(agent);
            Check.True(d.Class == cls && d.Device == device && d.Browser == browser,
                $"\"{(agent.Length > 40 ? agent[..40] + "…" : agent)}\" reads as {device} · {browser ?? "-"} ({d.Device} · {d.Browser ?? "-"})");
        }

        Check.True(SignInDevice.FromUserAgent(null).Device == SignInDevice.UnknownDevice,
            "no agent at all is still a session, called what it is");
    }

    private static void Lifecycle()
    {
        Check.Section("Sign-in sessions / start, use, follow the stamp, end");

        var clock = new FixedClock();
        var user = UserId.New();
        var stamp = Guid.NewGuid();
        var digest = SignInSession.DigestOf("a-device-token-the-browser-keeps-for-a-year");
        var phone = SignInDevice.FromUserAgent("Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) Version/17.5 Safari/604.1");

        Check.True(digest.Length == SignInSession.DigestLength && digest.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'))
                   && digest == SignInSession.DigestOf("a-device-token-the-browser-keeps-for-a-year"),
            "a device token is kept as its SHA-256 in lower-case hex, the same every time");

        Check.Fails(SignInSession.Start(user, "not-a-digest", phone, null, null, false, stamp, false, clock),
            "session.device", "a session refuses anything that is not a digest where the device goes");
        Check.Fails(SignInSession.Start(user, digest.ToUpperInvariant(), phone, null, null, false, stamp, false, clock),
            "session.device", "including the right digest in the wrong case");

        var known = SignInSession.Start(user, digest, phone, "Tbilisi", "ge", true, stamp, newDevice: false, clock).Value;
        Check.True(known.Device == "iPhone" && known.Browser == "Safari" && known.Class == DeviceClass.Phone
                   && known.City == "Tbilisi" && known.Country == "GE" && known.Persistent
                   && known.StartedAt == clock.UtcNow && known.LastSeenAt == clock.UtcNow && known.EndedAt is null,
            "a session records the device, the place the edge named and when it began");
        Check.True(known.DomainEvents.Count == 0, "a known device raises nothing");

        var fresh = SignInSession.Start(user, digest, phone, "Tbilisi", "GE", false, stamp, newDevice: true, clock).Value;
        var raised = fresh.DomainEvents.OfType<SignedInFromNewDevice>().SingleOrDefault();
        Check.True(raised is not null && raised.SessionId == fresh.Id && raised.UserId == user
                   && raised.Device == "iPhone" && raised.Browser == "Safari" && raised.City == "Tbilisi" && raised.Country == "GE",
            "a new one raises SignedInFromNewDevice, carrying what the notice says and the session to end");

        Check.True(known.IsOpen(stamp, clock.UtcNow), "a session is open under the stamp it was issued with");
        Check.True(!known.IsOpen(Guid.NewGuid(), clock.UtcNow),
            "and over the moment the account's stamp turns - a password change ends it with no write");

        clock.Advance(TimeSpan.FromMinutes(2));
        Check.True(!known.Touch(clock) && known.LastSeenAt == known.StartedAt,
            "use inside the interval does not move \"last seen\", so most requests write nothing");
        clock.Advance(SignInSession.TouchInterval);
        Check.True(known.Touch(clock) && known.LastSeenAt == clock.UtcNow, "use after it does");

        Check.True(known.IsOpen(stamp, clock.UtcNow + SignInSession.Lifetime - TimeSpan.FromSeconds(1))
                   && !known.IsOpen(stamp, clock.UtcNow + SignInSession.Lifetime),
            "a session unused for the cookie's lifetime is over: its cookie has expired");

        var turned = Guid.NewGuid();
        Check.Ok(known.Restamp(turned), "the session that turned the stamp follows it");
        Check.True(known.IsOpen(turned, clock.UtcNow), "and stays open under the new one");

        Check.Ok(known.End(clock), "a session is signed out");
        var endedAt = known.EndedAt;
        clock.Advance(TimeSpan.FromMinutes(1));
        Check.Ok(known.End(clock), "signing it out twice is not an error");
        Check.True(known.EndedAt == endedAt && !known.IsOpen(turned, clock.UtcNow),
            "it keeps the first moment, and stays over");
        Check.Fails(known.Restamp(Guid.NewGuid()), "session.ended",
            "a signed-out session cannot be brought back by a stamp");
    }

    private static void Places()
    {
        Check.Section("Sign-in sessions / a place is what the edge said, or nothing");

        Check.True(SignInSession.NormaliseCity(" Tbilisi ") == "Tbilisi", "a city is kept as the edge spelled it");
        Check.True(SignInSession.NormaliseCity("Saint-Denis") == "Saint-Denis"
                   && SignInSession.NormaliseCity("St. John's") == "St. John's"
                   && SignInSession.NormaliseCity("Кутаиси") == "Кутаиси",
            "with the punctuation place names use, in any script");
        Check.True(SignInSession.NormaliseCity("<script>") is null && SignInSession.NormaliseCity("10.0.0.1") is null,
            "anything that is not a place name is not stored as free text");
        Check.True(SignInSession.NormaliseCity(new string('a', SignInSession.MaxCityLength + 1)) is null
                   && SignInSession.NormaliseCity("  ") is null && SignInSession.NormaliseCity(null) is null,
            "nor anything too long, or empty");

        var clock = new FixedClock();
        var device = SignInDevice.FromUserAgent(null);
        var digest = SignInSession.DigestOf("t");
        Check.True(SignInSession.Start(UserId.New(), digest, device, null, "XX", false, Guid.NewGuid(), false, clock).Value.Country is null
                   && SignInSession.Start(UserId.New(), digest, device, null, "T1", false, Guid.NewGuid(), false, clock).Value.Country is null,
            "Cloudflare's unknown and Tor answers are not countries");
    }

    private static void AccountDates()
    {
        Check.Section("Users / when the password changed and two-factor was paired");

        var clock = new FixedClock();
        var user = User.Register(EmailAddress.Create("dates@example.com").Value, "Dates", UserRole.Owner, clock).Value;

        Check.True(user.PasswordChangedAt is null && user.TwoFactorEnabledAt is null, "a new account has neither");

        clock.Advance(TimeSpan.FromDays(1));
        user.SetPassword(PasswordHash.FromHashed(new string('a', 60)).Value, clock);
        var changed = clock.UtcNow;
        Check.True(user.PasswordChangedAt == changed, "setting a password records when");

        var stamp = user.SecurityStamp;
        clock.Advance(TimeSpan.FromDays(30));
        Check.Ok(user.UpgradePasswordHash(PasswordHash.FromHashed(new string('b', 60)).Value),
            "a stored hash is upgraded in place");
        Check.True(user.SecurityStamp == stamp && user.PasswordChangedAt == changed,
            "and an upgrade ends no session and is not a change the owner made");

        Check.Ok(user.EnableTwoFactor(new string('s', 32), clock), "two-factor paired");
        Check.True(user.TwoFactorEnabledAt == clock.UtcNow, "on a recorded day");
        Check.Ok(user.DisableTwoFactor(), "and unpaired");
        Check.True(user.TwoFactorEnabledAt is null, "which clears the day with it");

        user.EnableTwoFactor(new string('s', 32), clock);
        user.Suspend("leaving");
        Check.Ok(user.Erase(), "an erased account");
        Check.True(user.PasswordChangedAt is null && user.TwoFactorEnabledAt is null,
            "keeps neither date: they are about the person, not the history");
    }
}
