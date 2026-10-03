using System.Threading.RateLimiting;

namespace Folio.Api.Infrastructure;

public static class RateLimitPolicies
{
    /// <summary>Public write endpoints that a bot would happily flood.</summary>
    public const string PublicWrite = "public-write";

    /// <summary>
    /// Credential endpoints. Tighter than anything else here, because this is the one place
    /// where unlimited retries turn a guessable password into an inevitable one.
    /// </summary>
    public const string Credentials = "credentials";

    /// <summary>
    /// Asking for the CV. SPEC 20 wants a limit per address as well as per IP: one IP behind a
    /// corporate NAT is a whole office, and one address hammered from many IPs is the abuse the
    /// per-IP limit alone would miss.
    /// </summary>
    public const string CvRequest = "cv-request";

    /// <summary>
    /// Visit batches. Looser than the other public writes, because a reader sends one on every
    /// page and a flush every few seconds; tight enough that a script cannot fill the table.
    /// Partitioned on the address, held in memory for the window and written nowhere - the one
    /// use of the address SPEC 4.1 allows.
    /// </summary>
    public const string Visits = "visits";

    /// <summary>
    /// Reads its numbers from configuration, defaulting to the values that were compiled in
    /// before it did.
    ///
    /// <para>Two reasons, and the second is the honest one. A rate limit is exactly the setting
    /// an operator needs to move without a redeploy: the right number is discovered from real
    /// traffic, and a limit that can only be changed by shipping code is a limit that stays wrong
    /// until someone has time. That alone justifies it.</para>
    ///
    /// <para>The second reason is that a fixed five-per-five-minutes on credentials made a test
    /// of account suspension impossible to write honestly. The suite signs in several times, hit
    /// the limiter, and the assertion "a suspended account cannot sign in" passed on a 429 - which
    /// it would have done just as happily if suspension did nothing at all. A limit the tests
    /// cannot raise does not make the system safer; it makes one of its guarantees untestable.</para>
    /// </summary>
    public static IServiceCollection AddFolioRateLimiting(
        this IServiceCollection services, IConfiguration configuration) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            var credentials = Limit(configuration, "Credentials", permits: 5, minutes: 5);
            var cv = Limit(configuration, "CvRequest", permits: 3, minutes: 60);
            var publicWrite = Limit(configuration, "PublicWrite", permits: 5, minutes: 10);
            var visits = Limit(configuration, "Visits", permits: 120, minutes: 10);

            options.AddPolicy(Visits, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => visits));

            options.AddPolicy(Credentials, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => credentials));

            // Partitioned on the address when there is one, and on the IP otherwise. Reading the
            // body would consume it, so the address travels in a header the endpoint also sets
            // from the parsed request - see CvEndpoints.
            options.AddPolicy(CvRequest, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: context.Request.Headers["X-Cv-Address"].ToString() is { Length: > 0 } address
                    ? $"email:{address.ToLowerInvariant()}"
                    : $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
                factory: _ => cv));

            options.AddPolicy(PublicWrite, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => publicWrite));
        });

    /// <summary>
    /// One policy's numbers. A configured value at or below zero is ignored rather than obeyed:
    /// a typo that switched a limiter off would be silent, and a limiter nobody can see is off is
    /// worse than one set too high.
    /// </summary>
    private static FixedWindowRateLimiterOptions Limit(
        IConfiguration configuration, string name, int permits, int minutes)
    {
        var configured = configuration.GetValue<int?>($"RateLimits:{name}:PermitLimit");
        var window = configuration.GetValue<int?>($"RateLimits:{name}:WindowMinutes");

        return new FixedWindowRateLimiterOptions
        {
            PermitLimit = configured is > 0 ? configured.Value : permits,
            Window = TimeSpan.FromMinutes(window is > 0 ? window.Value : minutes),
            QueueLimit = 0
        };
    }
}
