namespace Folio.Api.Infrastructure;

/// <summary>
/// Headers a JSON API should always send.
/// </summary>
public static class SecurityHeadersMiddleware
{
    /// <summary>
    /// How long the application itself took, sent on every response.
    ///
    /// <para>Without it, "the page feels slow" has to be debugged by guessing which layer is
    /// responsible. With it the browser's own network panel separates the server's time from
    /// the network's, which is the distinction that decides where to look.</para>
    ///
    /// <para>Written on the response-starting callback rather than after the pipeline returns:
    /// once the first byte is on the wire the headers are already gone, and setting one then is
    /// silently ignored.</para>
    /// </summary>
    public static IApplicationBuilder UseFolioServerTiming(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();

            context.Response.OnStarting(() =>
            {
                var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
                context.Response.Headers["Server-Timing"] =
                    string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"app;dur={elapsed.TotalMilliseconds:F1}");
                return Task.CompletedTask;
            });

            await next();
        });

    /// <summary>
    /// The API itself returns no HTML, so its content policy can deny everything: if a bug ever
    /// causes an HTML response, the browser renders it inert.
    /// </summary>
    private const string ApiPolicy = "default-src 'none'; frame-ancestors 'none'";

    /// <summary>
    /// Swagger UI is HTML, and it is served by this same application — so the deny-everything
    /// policy above would render it as a blank white page. Its own assets are same-origin; the
    /// inline allowances are what Swagger UI's bootstrap script requires.
    /// </summary>
    private const string DocsPolicy =
        "default-src 'self'; " +
        "script-src 'self' 'unsafe-inline'; " +
        "style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data:; " +
        "font-src 'self' data:; " +
        "connect-src 'self'; " +
        "frame-ancestors 'none'";

    public static IApplicationBuilder UseFolioSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

            // Isolation headers. The API returns JSON, so nothing legitimate embeds it or shares
            // a browsing context with it - which makes the strictest values free here, and makes
            // this response useless as a gadget in a cross-origin leak.
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";

            headers.Remove("X-Powered-By");

            headers["Content-Security-Policy"] = IsDocumentation(context.Request.Path)
                ? DocsPolicy
                : ApiPolicy;

            // Only over TLS, and never on the loopback name: a max-age pinned against localhost
            // would make every other local project on that host https-only for two years, which
            // is a very hard thing to undo from a browser.
            if (context.Request.IsHttps && !context.Request.Host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                headers["Strict-Transport-Security"] = "max-age=63072000; includeSubDomains";

            await next();
        });

    private static bool IsDocumentation(PathString path) =>
        path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase);
}
