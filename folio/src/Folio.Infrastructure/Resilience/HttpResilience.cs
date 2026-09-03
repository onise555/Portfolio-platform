using Microsoft.Extensions.DependencyInjection;

namespace Folio.Infrastructure.Resilience;

/// <summary>
/// The resilience SPEC 9 asks for on every external call, in one place.
///
/// <para>Three behaviours, and the reasoning for each. <b>Retry with jitter</b>, because a
/// downstream that hiccuped usually answers a moment later - and because retrying on a fixed
/// schedule makes every instance retry in lockstep, which is how a brief stumble becomes a
/// thundering herd. <b>A circuit breaker</b>, because continuing to call something that is
/// plainly down wastes the caller's threads as well as the callee's. <b>A timeout</b>, because a
/// request that never returns holds a connection for as long as the process lives.</para>
///
/// <para>The numbers are deliberately modest. These calls happen inside outbox handlers, which
/// already retry with their own exponential backoff over half an hour - so this layer only has to
/// survive a blip, not an outage. Doing more here would multiply the two retry budgets together.</para>
/// </summary>
public static class HttpResilience
{
    public static IHttpClientBuilder AddFolioResilience(this IHttpClientBuilder builder)
    {
        builder.AddStandardResilienceHandler(options =>
        {
            options.Retry.MaxRetryAttempts = 2;
            options.Retry.Delay = TimeSpan.FromSeconds(1);
            options.Retry.UseJitter = true;

            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(10);

            // Must exceed the attempt timeout, or a single slow call trips the breaker.
            options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
            options.CircuitBreaker.FailureRatio = 0.5;
            options.CircuitBreaker.MinimumThroughput = 5;
            options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(15);

            // The whole operation, retries included. Kept above attempts x timeout so the total
            // budget is not the thing that cuts a legitimate second attempt short.
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(40);
        });

        return builder;
    }
}
