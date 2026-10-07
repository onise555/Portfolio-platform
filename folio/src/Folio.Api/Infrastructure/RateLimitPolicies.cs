using System.Threading.RateLimiting;

namespace Folio.Api.Infrastructure;

/// <summary>
/// SPEC 7.3 names three shapes and says which route gets which: a sliding window on feedback, a
/// token bucket on the assistant, a concurrency limit on upload. Each shape answers a different
/// question, which is why one fixed window on everything was not enough.
///
/// <para>A <b>sliding window</b> for a form a stranger fills in: it refuses a burst without the
/// cliff a fixed window has at the boundary, where ten requests at 09:59 and ten at 10:00 are
/// both allowed. A <b>token bucket</b> for the assistant: a conversation is bursty by nature -
/// three questions in a minute, then nothing - and a bucket lets the burst through while the
/// refill rate caps what an hour can cost in model calls. A <b>concurrency limit</b> for upload:
/// the cost of an upload is not how often it happens but how many are decoded at once, and a
/// window cannot say "two at a time".</para>
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>
    /// Feedback submission: a sliding window per caller. The one form a stranger can post to the
    /// owner's site, and the one a bot would happily flood.
    /// </summary>
    public const string Feedback = "feedback";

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

    /// The assistant: a token bucket per caller. Every message may reach a paid model, and the
    /// bucket is what turns "a conversation" into a bounded cost without refusing the burst a
    /// real conversation is.
    /// </summary>
    public const string Assistant = "assistant";

    /// <summary>
    /// Upload: a concurrency limit for the whole instance rather than per caller. Decoding and
    /// stripping an image holds memory for as long as it runs, and the limit is on what the
    /// process can afford at once - the owner is the only caller, so a per-caller bucket would
    /// measure nothing.
    /// </summary>
    public const string Upload = "upload";

    /// <summary>
    /// Starting a passkey sign-in. Separate from <see cref="Credentials"/> because the login page
    /// now asks for a challenge on every load, so the browser can offer a passkey in the address
    /// field before anybody types - and five page loads in five minutes would otherwise lock a
    /// person out of the password form they had not touched yet. Starting a ceremony proves
    /// nothing and grants nothing: the challenge is useless without the authenticator, and the
    /// completion, where a guess would be checked, stays under the credential limit.
    /// </summary>
    public const string PasskeyBegin = "passkey-begin";

    /// <summary>
    /// The refusal a limiter answers with, in the same shape as every other refusal here. A bare
    /// 429 with no body was the one failure a client could not branch on by code.
    /// </summary>
    public static readonly Folio.Domain.Common.Error RateLimited = new("http.rate_limited",
        "Too many requests; wait the number of seconds in Retry-After and try again.");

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

            // A problem body with a stable code, and Retry-After. The windowed limiters know when
            // the next permit frees up and say so; the concurrency limiter does not, so it says
            // one second, which is the honest order of magnitude for an upload finishing.
            options.OnRejected = async (context, ct) =>
            {
                var seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                    ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                    : 1;

                context.HttpContext.Response.Headers.RetryAfter =
                    seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

                await Common.ApiResults.Problem(RateLimited).ExecuteAsync(context.HttpContext);
            };

            var credentials = Fixed(configuration, "Credentials", permits: 5, minutes: 5);
            var cv = Fixed(configuration, "CvRequest", permits: 3, minutes: 60);
            var feedback = Sliding(configuration, "Feedback", permits: 5, minutes: 10);
            var assistant = Bucket(configuration, "Assistant", tokens: 20, perPeriod: 10, seconds: 60);
            var upload = Concurrent(configuration, "Upload", permits: 2);
            var visits = Fixed(configuration, "Visits", permits: 120, minutes: 10);
            var passkeyBegin = Fixed(configuration, "PasskeyBegin", permits: 60, minutes: 5);

            options.AddPolicy(PasskeyBegin, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: Caller(context),
                factory: _ => passkeyBegin));

            options.AddPolicy(Visits, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => visits));

            options.AddPolicy(Credentials, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: Caller(context),
                factory: _ => credentials));

            // Partitioned on the address when there is one, and on the IP otherwise. Reading the
            // body would consume it, so the address travels in a header the endpoint also sets
            // from the parsed request - see CvEndpoints.
            options.AddPolicy(CvRequest, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: context.Request.Headers["X-Cv-Address"].ToString() is { Length: > 0 } address
                    ? $"email:{address.ToLowerInvariant()}"
                    : $"ip:{Caller(context)}",
                factory: _ => cv));

            options.AddPolicy(Feedback, context => RateLimitPartition.GetSlidingWindowLimiter(
                partitionKey: Caller(context),
                factory: _ => feedback));

            options.AddPolicy(Assistant, context => RateLimitPartition.GetTokenBucketLimiter(
                partitionKey: Caller(context),
                factory: _ => assistant));

            // One partition for everyone: the limit is the instance's, not the caller's.
            options.AddPolicy(Upload, _ => RateLimitPartition.GetConcurrencyLimiter(
                partitionKey: "instance",
                factory: _ => upload));
        });

    private static string Caller(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    /// <summary>
    /// One policy's numbers. A configured value at or below zero is ignored rather than obeyed:
    /// a typo that switched a limiter off would be silent, and a limiter nobody can see is off is
    /// worse than one set too high.
    /// </summary>
    private static FixedWindowRateLimiterOptions Fixed(
        IConfiguration configuration, string name, int permits, int minutes) =>
        new()
        {
            PermitLimit = Positive(configuration, name, "PermitLimit", permits),
            Window = TimeSpan.FromMinutes(Positive(configuration, name, "WindowMinutes", minutes)),
            QueueLimit = 0
        };

    /// <summary>
    /// Five segments, so the window slides in two-minute steps at the default: fine enough that
    /// the boundary cliff is gone, coarse enough that the limiter holds five counters per caller
    /// rather than a timestamp per request.
    /// </summary>
    private static SlidingWindowRateLimiterOptions Sliding(
        IConfiguration configuration, string name, int permits, int minutes) =>
        new()
        {
            PermitLimit = Positive(configuration, name, "PermitLimit", permits),
            Window = TimeSpan.FromMinutes(Positive(configuration, name, "WindowMinutes", minutes)),
            SegmentsPerWindow = 5,
            QueueLimit = 0
        };

    /// <summary>
    /// <paramref name="tokens"/> is the burst a caller may spend at once; <paramref name="perPeriod"/>
    /// tokens come back every <paramref name="seconds"/>. The defaults let a conversation open and
    /// ask nineteen questions straight off, and then sustain ten a minute - more than a person
    /// types, less than a script does.
    /// </summary>
    private static TokenBucketRateLimiterOptions Bucket(
        IConfiguration configuration, string name, int tokens, int perPeriod, int seconds) =>
        new()
        {
            TokenLimit = Positive(configuration, name, "TokenLimit", tokens),
            TokensPerPeriod = Positive(configuration, name, "TokensPerPeriod", perPeriod),
            ReplenishmentPeriod = TimeSpan.FromSeconds(Positive(configuration, name, "ReplenishmentSeconds", seconds)),
            AutoReplenishment = true,
            QueueLimit = 0
        };

    /// <summary>
    /// No queue: a third upload while two are decoding is refused at once rather than held, so
    /// the admin sees a 429 it can retry instead of a request that hangs for the length of two
    /// strangers' photographs.
    /// </summary>
    private static ConcurrencyLimiterOptions Concurrent(
        IConfiguration configuration, string name, int permits) =>
        new()
        {
            PermitLimit = Positive(configuration, name, "PermitLimit", permits),
            QueueLimit = 0
        };

    private static int Positive(IConfiguration configuration, string name, string key, int fallback)
    {
        var configured = configuration.GetValue<int?>($"RateLimits:{name}:{key}");
        return configured is > 0 ? configured.Value : fallback;
    }
}
