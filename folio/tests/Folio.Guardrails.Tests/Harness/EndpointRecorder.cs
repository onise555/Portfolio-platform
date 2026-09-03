using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Folio.Guardrails;

/// <summary>
/// Records which endpoints the suite actually executed.
///
/// <para>Written to answer a question the check count cannot: 1900 assertions is a large number,
/// and a large number is persuasive whether or not it covers anything. The audit log was marked
/// present and correct in the architecture, registered in the container, and exercised by nothing
/// at all — so "how many checks are there" turned out to be a different question from "how much of
/// the system has ever run under one".</para>
///
/// <para>A start filter rather than a change to the application: the recorder wraps the pipeline
/// from outside, and nothing in <c>Program.cs</c> knows it exists. It reads the endpoint after the
/// request completes, which is when routing has already chosen one.</para>
/// </summary>
internal sealed class EndpointRecorder : IStartupFilter
{
    private static readonly HashSet<string> Seen = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    public static IReadOnlyCollection<string> Executed
    {
        get { lock (Gate) return Seen.ToList(); }
    }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, proceed) =>
        {
            await proceed(context);

            if (context.GetEndpoint() is RouteEndpoint endpoint
                && endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName is { } name)
            {
                lock (Gate) Seen.Add(name);
            }
        });

        next(app);
    };
}
