using Folio.Infrastructure.Caching;
using Folio.Infrastructure.Media;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Passkeys;
using Folio.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace Folio.Api.Infrastructure;

/// <summary>
/// What has to be true before this process serves its first request outside Development.
///
/// <para>Nothing checked configuration at all. Every options class bound silently, and several of
/// them have defaults that are correct on a laptop and wrong on a server in a way that produces
/// no error - only behaviour nobody asked for:</para>
///
/// <list type="bullet">
/// <item><c>Passkeys:ServerDomain</c> defaults to <c>localhost</c>. A credential is bound to the
/// relying-party id, so on a real domain every registration and every assertion is checked against
/// the wrong one. Sign-in does not degrade; it stops, and the log says the origin did not
/// match.</item>
/// <item><c>Cors:Origins</c> falls back to <c>http://localhost:4200</c>. The deployed frontend is
/// refused by the browser and a developer's laptop is allowed - both wrong, and the failure
/// appears in the browser console rather than in any server log.</item>
/// <item>Every notification channel is empty by default, and an unconfigured channel parks its
/// messages. Parking is terminal here, so the owner is not notified and nothing reports that
/// they were not.</item>
/// </list>
///
/// <para>Two lists, because these are two different mistakes. A <b>fault</b> is a setting whose
/// default is actively wrong in production - the process refuses to start, all of them reported at
/// once rather than one restart per mistake. A <b>notice</b> is a capability that is switched off,
/// which is a legitimate choice and still worth saying out loud on the one day somebody is
/// watching the startup log.</para>
///
/// <para>Development is exempt: the defaults are correct there, which is why they were chosen.</para>
/// </summary>
public static class StartupPreflight
{
    public static void Verify(WebApplication app)
    {
        if (app.Environment.IsDevelopment()) return;

        var config = app.Configuration;
        var logger = app.Logger;

        var faults = new List<string>();
        var notices = new List<string>();

        // ---- faults: a default that is wrong here, silently ----

        var passkeys = app.Services.GetRequiredService<IOptions<PasskeyOptions>>().Value;

        if (string.Equals(passkeys.ServerDomain, "localhost", StringComparison.OrdinalIgnoreCase))
            faults.Add("Passkeys:ServerDomain is still 'localhost'. A passkey is bound to the "
                       + "relying-party id, so on any other host every sign-in fails the origin "
                       + "check. Set it to the domain this is served from.");

        if (passkeys.Origins.Length == 0)
            faults.Add("Passkeys:Origins is empty. The assertion is checked against this exact "
                       + "list, including scheme and port, so no passkey can be used.");
        else if (passkeys.Origins.Any(o => o.Contains("localhost", StringComparison.OrdinalIgnoreCase)))
            faults.Add("Passkeys:Origins still contains a localhost origin: "
                       + string.Join(", ", passkeys.Origins));

        var cors = config.GetSection("Cors:Origins").Get<string[]>();

        if (cors is null || cors.Length == 0)
            faults.Add("Cors:Origins is not set, so the fallback allows http://localhost:4200 and "
                       + "nothing else. The deployed frontend will be refused by the browser.");
        else if (cors.Any(o => o.Contains("localhost", StringComparison.OrdinalIgnoreCase)))
            faults.Add("Cors:Origins still contains a localhost origin: " + string.Join(", ", cors));

        // The proxy's own address, and the headers are ignored without it - deliberately, because
        // trusting an unlisted proxy is how a client spoofs its own address. The consequence is
        // quiet: every request appears to come from the proxy, so rate limits are shared by every
        // visitor at once and the audit log records one address for the internet.
        var proxies = config.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>();

        if (proxies is null || proxies.Length == 0)
            faults.Add("ForwardedHeaders:KnownProxies is empty. UseForwardedHeaders runs first in "
                       + "the pipeline and will ignore X-Forwarded-*, so every request reads as "
                       + "coming from the proxy: one rate-limit bucket for the whole internet, and "
                       + "an audit trail with one address in it.");

        // A header that reports how many queries a response ran. Useful in the guardrail suite,
        // and an internals leak on a public endpoint.
        if (config.GetValue<bool>("Diagnostics:ExposeQueryCount"))
            faults.Add("Diagnostics:ExposeQueryCount is on. That header reports internal query "
                       + "counts to anyone who asks for a page.");

        // The secret switches the check on; the site key is what lets a page pass it. One without
        // the other refuses every message and CV request with form.turnstile_failed.
        var turnstile = app.Services.GetRequiredService<IOptions<TurnstileOptions>>().Value;
        if (turnstile.IsConfigured && string.IsNullOrWhiteSpace(turnstile.SiteKey))
            faults.Add("Turnstile:SecretKey is set and Turnstile:SiteKey is not. The check is on, "
                       + "but no page can render the challenge, so every public form is refused.");

        // ---- notices: switched off, which may well be intended ----

        var media = app.Services.GetRequiredService<IOptions<MediaStorageOptions>>().Value;

        if (!Path.IsPathRooted(media.Root))
            notices.Add($"Media:Root is the relative path '{media.Root}', so uploads land beside "
                        + "the working directory. In a container that is usually not the mounted "
                        + "volume, and the files disappear with the container.");

        if (string.IsNullOrWhiteSpace(config["DataProtection:KeysPath"]))
            notices.Add("DataProtection:KeysPath is empty, so the keys that sign the sign-in cookie "
                        + "live in the container and every redeploy signs everybody out. Point it "
                        + "at a directory on the data volume.");

        var email = app.Services.GetRequiredService<IOptions<EmailOptions>>().Value;
        if (string.IsNullOrWhiteSpace(email.Host))
            notices.Add("Email is not configured, so any notification routed to email is parked "
                        + "and never delivered.");

        var telegram = app.Services.GetRequiredService<IOptions<TelegramOptions>>().Value;
        if (string.IsNullOrWhiteSpace(telegram.BotToken))
            notices.Add("Telegram is not configured, so notifications on that channel are parked.");

        var cache = app.Services.GetRequiredService<IOptions<CacheOptions>>().Value;
        if (string.IsNullOrWhiteSpace(cache.RedisConnection))
            notices.Add("Cache:RedisConnection is empty, so the output cache is per-process. That "
                        + "is correct for one instance and wrong for two: a page evicted on one "
                        + "stays served by the other.");

        foreach (var notice in notices)
            logger.LogWarning("Preflight: {Notice}", notice);

        if (faults.Count == 0)
        {
            logger.LogInformation(
                "Preflight passed in {Environment} ({Notices} capability notice(s)).",
                app.Environment.EnvironmentName, notices.Count);
            return;
        }

        // All of them, in one throw. Reporting the first would cost one deploy per mistake, and
        // these are exactly the settings somebody is filling in for the first time.
        foreach (var fault in faults)
            logger.LogCritical("Preflight: {Fault}", fault);

        throw new InvalidOperationException(
            $"Startup preflight found {faults.Count} configuration fault(s) in "
            + $"{app.Environment.EnvironmentName}:{Environment.NewLine}  - "
            + string.Join(Environment.NewLine + "  - ", faults));
    }
}
