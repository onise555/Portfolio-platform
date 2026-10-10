using Folio.Domain.Visits;

namespace Folio.Domain.Users;

/// <summary>
/// What a sign-in came from, in the words the account screen uses: "iPhone · Safari",
/// "Windows PC · Edge".
///
/// <para>Read from the User-Agent once, when the session starts, and the header itself is never
/// kept. A full agent string is one of the dozen values a tracker combines into a fingerprint;
/// the owner needs only enough to recognise their own phone in a list and to spot one that is
/// not theirs, and three short words do that. The parse is deliberately coarse - no versions, no
/// models - because a version number would make two sessions from the same browser look like two
/// devices after an update, and a model name is the part of the string that identifies.</para>
///
/// <para>Order matters below, because agent strings lie by inclusion: Edge says it is Chrome and
/// Safari, Chrome says it is Safari, and every browser on an iPhone says it is Safari. The
/// specific claims are checked before the general ones.</para>
/// </summary>
public sealed record SignInDevice(DeviceClass Class, string Device, string? Browser)
{
    public const int MaxDeviceLength = 32;
    public const int MaxBrowserLength = 32;

    /// <summary>What a session is called when the request said nothing recognisable.</summary>
    public const string UnknownDevice = "Unknown device";

    public static SignInDevice FromUserAgent(string? userAgent)
    {
        var ua = userAgent ?? string.Empty;

        var (deviceClass, device) = Platform(ua);
        return new SignInDevice(deviceClass, device, BrowserOf(ua));
    }

    private static (DeviceClass, string) Platform(string ua)
    {
        // iPadOS 13 and later ask for the desktop site and say "Macintosh"; that iPad reads as a
        // Mac here, which is what its own browser claims to be and is the honest best guess.
        if (Has(ua, "iPad")) return (DeviceClass.Tablet, "iPad");
        if (Has(ua, "iPhone") || Has(ua, "iPod")) return (DeviceClass.Phone, "iPhone");

        // Android phones carry "Mobile"; Android tablets leave it out - Google's own rule for
        // telling them apart.
        if (Has(ua, "Android"))
            return Has(ua, "Mobile")
                ? (DeviceClass.Phone, "Android phone")
                : (DeviceClass.Tablet, "Android tablet");

        if (Has(ua, "CrOS")) return (DeviceClass.Desktop, "Chromebook");
        if (Has(ua, "Windows")) return (DeviceClass.Desktop, "Windows PC");
        if (Has(ua, "Macintosh") || Has(ua, "Mac OS X")) return (DeviceClass.Desktop, "Mac");
        if (Has(ua, "Linux") || Has(ua, "X11")) return (DeviceClass.Desktop, "Linux PC");

        return (DeviceClass.Desktop, UnknownDevice);
    }

    private static string? BrowserOf(string ua)
    {
        if (Has(ua, "Edg/") || Has(ua, "EdgA/") || Has(ua, "EdgiOS/")) return "Edge";
        if (Has(ua, "OPR/") || Has(ua, "OPT/") || Has(ua, "Opera")) return "Opera";
        if (Has(ua, "SamsungBrowser/")) return "Samsung Internet";
        if (Has(ua, "YaBrowser/")) return "Yandex Browser";
        if (Has(ua, "Firefox/") || Has(ua, "FxiOS/")) return "Firefox";
        if (Has(ua, "CriOS/") || Has(ua, "Chrome/") || Has(ua, "Chromium/")) return "Chrome";
        if (Has(ua, "Safari/") && Has(ua, "Version/")) return "Safari";

        // curl, a script, a client with no agent at all: a session with no browser name is still
        // a session, and the list says what it knows rather than inventing the rest.
        return null;
    }

    private static bool Has(string ua, string token) => ua.Contains(token, StringComparison.Ordinal);
}
