using Microsoft.AspNetCore.Antiforgery;

namespace Folio.Api.Infrastructure;

/// <summary>
/// Double-submit CSRF protection, layered under the auth cookie's <c>SameSite=Strict</c>.
///
/// <para>SameSite=Strict already stops the ordinary cross-site form post, and it was the whole
/// defence until now. It is not quite enough on its own: it is a browser behaviour rather than a
/// server check, older browsers ignore it, and a same-site subdomain that ever gets compromised
/// is inside it. The specification listed antiforgery as outstanding, and this is it.</para>
///
/// <para>The shape is the one a JSON API and a SPA can both use: the server issues a token in a
/// readable cookie, the client echoes it in a header, and the server checks the two agree. A
/// cross-origin attacker can cause the cookie to be sent but cannot read it to set the header,
/// which is the entire mechanism.</para>
///
/// <para>Only cookie-authenticated, state-changing requests are checked. A GET changes nothing,
/// and an anonymous request has no session to ride on - demanding a token there would break the
/// login call that has not got a session yet.</para>
///
/// <para>Which is also why the token is issued narrowly rather than to everyone. Storing one
/// stamps <c>Cache-Control: no-store</c> and two cookies onto the response, and any of those
/// disqualifies it from every cache there is. Handing one to a visitor who will never be asked
/// for it bought nothing and made the whole public surface uncacheable.</para>
/// </summary>
public static class AntiforgeryMiddleware
{
    public const string HeaderName = "X-XSRF-TOKEN";
    public const string CookieName = "XSRF-TOKEN";

    public static IApplicationBuilder UseFolioAntiforgery(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();

            // An endpoint that declares itself cookieless is outside both halves of this: no
            // token is issued to it and none is demanded. Visit ingestion is the case - SPEC 4.1
            // promises the visitor no cookie, and the anonymous-write branch below would have
            // set one on every batch. Nothing is lost, because the request acts for nobody: it
            // reads no session and changes nothing on an authenticated caller's behalf.
            if (!IsSafe(context.Request.Method)
                && context.GetEndpoint()?.Metadata.GetMetadata<CookielessAttribute>() is not null)
            {
                await next(context);
                return;
            }

            // Issued to a caller who could actually need one, which is not everybody.
            //
            // It used to be issued on every safe request, and that quietly made the whole API
            // uncacheable. Storing a token makes ASP.NET stamp `Cache-Control: no-store, no-cache`
            // on the response and attach two Set-Cookie headers, and each of those on its own
            // disqualifies a response from the output cache, from a CDN and from the browser's
            // own. The sitemap, llms.txt, the CV and the structured data are all declared cached
            // for ten minutes; not one of them was ever stored, by any cache, anywhere.
            //
            // Nothing is lost by narrowing it, because only an authenticated write is ever
            // validated - see below. An anonymous visitor is never asked for a token, so issuing
            // one to them bought nothing and cost the entire caching layer.
            var needsToken = IsSafe(context.Request.Method)
                ? context.User.Identity?.IsAuthenticated == true
                : context.User.Identity?.IsAuthenticated != true;

            if (IsSafe(context.Request.Method) && !needsToken)
            {
                // An anonymous read: the cacheable case, and the one that has to stay untouched.
                await next(context);
                return;
            }

            // The unsafe-and-anonymous branch is sign-in and registration. They are exempt from
            // validation but are exactly where a client first needs a token - their responses were
            // never cacheable anyway.
            //
            // Issued as the response starts rather than on the way in, and that ordering is the
            // whole point. An antiforgery token is bound to the identity it was minted for, and
            // during a sign-in request the caller is still anonymous until the endpoint runs. A
            // token minted before that is an anonymous one, so the very next write answered
            // "The provided antiforgery token was meant for a different claims-based user than
            // the current user." - 403 on the first action any client takes after signing in, and
            // then working ever after, because any read in between quietly reissued the token.
            //
            // OnStarting runs after the endpoint and before the headers go out, which is the one
            // moment when the caller's identity is settled and a cookie can still be written.
            if (needsToken)
            {
                context.Response.OnStarting(() =>
                {
                    var tokens = antiforgery.GetAndStoreTokens(context);

                    if (tokens.RequestToken is { } token)
                        context.Response.Cookies.Append(CookieName, token, new CookieOptions
                        {
                            // Readable by script on purpose: the client has to echo it back in a
                            // header, which is exactly what a cross-origin attacker cannot do.
                            HttpOnly = false,
                            SameSite = SameSiteMode.Strict,
                            Secure = context.Request.IsHttps,
                            Path = "/",
                        });

                    return Task.CompletedTask;
                });

                await next(context);
                return;
            }

            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException failure)
            {
                // Logged with its reason. Swallowing it left the one line that says *why* the
                // token was refused - a stale token, a missing one, or one minted for a different
                // user - visible nowhere, and "403 auth.csrf" is the same message for all three.
                context.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("Folio.Api.Antiforgery")
                    .LogWarning("Antiforgery refused {Method} {Path}: {Reason}",
                        context.Request.Method, context.Request.Path, failure.Message);

                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/problem+json";

                await context.Response.WriteAsJsonAsync(new
                {
                    type = "about:blank",
                    title = "auth.csrf",
                    status = StatusCodes.Status403Forbidden,
                    code = "auth.csrf",
                    detail = $"A state-changing request needs the {HeaderName} header that matches the "
                             + $"{CookieName} cookie.",
                }, context.RequestAborted);

                return;
            }

            await next(context);
        });

    private static bool IsSafe(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
}
