using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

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

    public static IServiceCollection AddFolioRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(Credentials, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromMinutes(5),
                    QueueLimit = 0
                }));

            options.AddPolicy(PublicWrite, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromMinutes(10),
                    QueueLimit = 0
                }));
        });
}
