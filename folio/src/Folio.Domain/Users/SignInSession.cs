using Folio.Domain.Common;
using Folio.Domain.Visits;

namespace Folio.Domain.Users;

/// <summary>
/// One place an account is signed in: a browser on a device, from when it signed in to when it
/// was last seen, and whether it has been signed out.
///
/// <para>Until this existed a cookie was the session and nothing on the server knew how many there
/// were. "Sign out everywhere" could turn the security stamp and end all of them, and that was the
/// whole of session management - the owner who lost a phone had to sign out the laptop they were
/// holding too, and nobody could see that a browser they did not recognise was signed in at all.
/// The cookie now names the row it belongs to, every request checks the row is still open, and
/// ending one row ends exactly that browser.</para>
///
/// <para>The security stamp stays the master switch. A session carries the stamp it was issued
/// under, so a password change, a lock or "sign out everywhere" closes every row at once without a
/// second write: a row whose stamp is not the account's is over, whatever it says about itself.</para>
///
/// <para>What is stored is what the edge and the agent string say in public and nothing that
/// identifies: no address, no agent string, a city and a country only when Cloudflare names them,
/// and the device as three coarse words (<see cref="SignInDevice"/>). The device cookie is kept
/// as a digest, so the table cannot be used to forge one.</para>
/// </summary>
public sealed class SignInSession : AggregateRoot<SignInSessionId>
{
#pragma warning disable CS8618 // EF Core materialization
    private SignInSession() { }
#pragma warning restore CS8618

    /// <summary>
    /// How long a session lasts without being used - the cookie's own sliding window. A session
    /// not seen for this long has a cookie that has expired, so it is over even if nobody ended it.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>
    /// How often "last seen" is written. Every request is checked against the row; only one in
    /// five minutes writes to it, which is as fine as "now" on the account screen ever needs to be.
    /// </summary>
    public static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long a device is remembered after it was last seen. A sign-in from a browser this
    /// account has not used for longer than this tells the owner, the same as a new one would:
    /// three months away is long enough for the device to have changed hands.
    /// </summary>
    public static readonly TimeSpan Remembered = TimeSpan.FromDays(90);

    /// <summary>A SHA-256 digest in lower-case hex.</summary>
    public const int DigestLength = 64;

    public const int MaxCityLength = 80;

    private SignInSession(
        SignInSessionId id, UserId userId, string deviceDigest, SignInDevice device,
        string? city, string? country, bool persistent, Guid stamp, DateTimeOffset at)
        : base(id)
    {
        UserId = userId;
        DeviceDigest = deviceDigest;
        Class = device.Class;
        Device = device.Device;
        Browser = device.Browser;
        City = city;
        Country = country;
        Persistent = persistent;
        Stamp = stamp;
        StartedAt = at;
        LastSeenAt = at;
    }

    public UserId UserId { get; private set; }

    /// <summary>
    /// The digest of the device cookie this browser carried when it signed in. The same browser
    /// keeps the same cookie across sign-ins, which is how a new device is told from a known one.
    /// </summary>
    public string DeviceDigest { get; private set; }

    public DeviceClass Class { get; private set; }

    /// <summary>"iPhone", "Windows PC", "Mac" - see <see cref="SignInDevice"/>.</summary>
    public string Device { get; private set; }

    /// <summary>"Safari", "Chrome"; null when the agent did not say.</summary>
    public string? Browser { get; private set; }

    /// <summary>The city Cloudflare names for the connection, or null when it does not.</summary>
    public string? City { get; private set; }

    /// <summary>ISO 3166-1 alpha-2, or null - the same two letters the visits module keeps.</summary>
    public string? Country { get; private set; }

    /// <summary>"Remember me": the cookie outlives the browser window.</summary>
    public bool Persistent { get; private set; }

    /// <summary>The account's security stamp when this session's cookie was last issued.</summary>
    public Guid Stamp { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>When it was signed out, from itself or from another session. Null while it is open.</summary>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>
    /// A session for an account that has just proved who it is.
    ///
    /// <para><paramref name="newDevice"/> is decided by the caller, which can see the account's
    /// other sessions; this type sees only itself. When it is true the session raises
    /// <see cref="SignedInFromNewDevice"/>, and the owner is told where it came from.</para>
    /// </summary>
    public static Result<SignInSession> Start(
        UserId userId, string? deviceDigest, SignInDevice device, string? city, string? country,
        bool persistent, Guid stamp, bool newDevice, IDateTimeProvider clock)
    {
        if (deviceDigest is null || deviceDigest.Length != DigestLength
            || !deviceDigest.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
            return Result<SignInSession>.Fail(new Error("session.device",
                "A session is recorded against the digest of its device cookie, 64 hex characters."));

        var at = clock.UtcNow;

        var session = new SignInSession(
            SignInSessionId.New(), userId, deviceDigest, Trimmed(device),
            NormaliseCity(city), CountryCode.Parse(country), persistent, stamp, at);

        if (newDevice)
            session.Raise(new SignedInFromNewDevice(
                userId, session.Id, session.Class, session.Device, session.Browser,
                session.City, session.Country, at));

        return Result<SignInSession>.Ok(session);
    }

    /// <summary>
    /// Whether this session may still be used: not signed out, issued under the account's current
    /// stamp, and seen within its lifetime.
    /// </summary>
    public bool IsOpen(Guid accountStamp, DateTimeOffset now) =>
        EndedAt is null && Stamp == accountStamp && now - LastSeenAt < Lifetime;

    /// <summary>
    /// Records that the session was used. True when "last seen" moved; false inside the interval,
    /// so a caller can skip the write.
    /// </summary>
    public bool Touch(IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        if (now - LastSeenAt < TouchInterval) return false;

        LastSeenAt = now;
        return true;
    }

    /// <summary>
    /// The account's stamp turned while this session was the one turning it - a password changed
    /// here, a passkey removed here - and its cookie is being issued again. It follows the stamp;
    /// every other session stays behind and is over.
    /// </summary>
    public Result Restamp(Guid stamp)
    {
        if (EndedAt is not null)
            return Result.Fail(new Error("session.ended", "This session has been signed out."));

        Stamp = stamp;
        return Result.Ok();
    }

    /// <summary>Signs it out. Ending a session twice is not an error: it is ended.</summary>
    public Result End(IDateTimeProvider clock)
    {
        EndedAt ??= clock.UtcNow;
        return Result.Ok();
    }

    /// <summary>
    /// What is stored for a device cookie: its SHA-256 in lower-case hex. The cookie itself never
    /// reaches the database, so a copy of the table cannot be turned back into one.
    /// </summary>
    public static string DigestOf(string deviceToken) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(deviceToken))).ToLowerInvariant();

    /// <summary>
    /// A city as the edge spelled it, or null. Letters, spaces and the punctuation place names use
    /// ("Saint-Denis", "St. John's"); anything else is not a city and is not stored as free text.
    /// </summary>
    public static string? NormaliseCity(string? raw)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > MaxCityLength) return null;

        return value.All(c => char.IsLetter(c) || c is ' ' or '-' or '\'' or '.' or '’')
            ? value
            : null;
    }

    private static SignInDevice Trimmed(SignInDevice d) => d with
    {
        Device = Cut(d.Device, SignInDevice.MaxDeviceLength) ?? SignInDevice.UnknownDevice,
        Browser = Cut(d.Browser, SignInDevice.MaxBrowserLength),
    };

    private static string? Cut(string? s, int max) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];
}
