namespace Folio.Api.Infrastructure;

/// <summary>
/// Headers a JSON API should always send.
/// </summary>
public static class SecurityHeadersMiddleware
{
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
            headers.Remove("X-Powered-By");

            headers["Content-Security-Policy"] = IsDocumentation(context.Request.Path)
                ? DocsPolicy
                : ApiPolicy;

            await next();
        });

    private static bool IsDocumentation(PathString path) =>
        path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase);
}
