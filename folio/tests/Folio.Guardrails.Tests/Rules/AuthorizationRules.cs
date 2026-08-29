using System.Net;
using Folio.TestKit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Guardrails;

/// <summary>
/// Proves default-deny across the whole endpoint table rather than at the three routes an
/// earlier spot check happened to name.
///
/// <para>Authorization used to live entirely in <c>Guarded()</c>, written by hand on each
/// endpoint. That works until one endpoint is written without it, and the failure mode of
/// forgetting is an open admin API that reads like ordinary code. The requirement now comes
/// from <c>WithFolioProblems</c>, so declaring the owner contract and enforcing it are the
/// same act — and this rule is what keeps that true as endpoints are added.</para>
///
/// <para>The route table is read from the application rather than from a list kept here: a
/// list would have to be remembered, and anything that has to be remembered is what this
/// suite exists to replace.</para>
/// </summary>
public static class AuthorizationRules
{
    /// <summary>
    /// The visitor-facing surface: reachable without signing in, by design.
    /// </summary>
    private static readonly string[] PublicPrefixes =
    {
        "api/public/", "s/", "media/", "swagger", "robots.txt", "health"
    };

    /// <summary>
    /// Named one by one rather than matched by prefix, because each is a deliberate hole and a
    /// prefix would quietly cover the next route added beside it. Signing in cannot require
    /// being signed in; changing a password can, and does.
    /// </summary>
    private static readonly string[] AnonymousRoutes =
    {
        "/",
        "api/auth/login", "api/auth/logout", "api/auth/me",
        "api/auth/forgot-password", "api/auth/reset-password",
        "api/users"
    };

    public static void Run(FolioAppFactory app)
    {
        Check.Section("Authorization / default-deny across the endpoint table");

        var endpoints = app.Services
            .GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()
            .ToList();

        Check.True(endpoints.Count > 50, $"the route table was read from the application ({endpoints.Count} endpoints)");

        var owner = endpoints
            .Where(e => !IsPublic(e.RoutePattern.RawText))
            .Where(e => !IsDeliberatelyAnonymous(e.RoutePattern.RawText))
            .ToList();

        Check.True(owner.Count > 40, $"{owner.Count} routes are owner-scoped and must refuse an anonymous caller");

        var unprotected = owner
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is null)
            .Select(e => Normalise(e.RoutePattern.RawText))
            .Where(r => !IsDeliberatelyAnonymous(r))
            .Distinct()
            .ToList();

        Check.True(unprotected.Count == 0,
            unprotected.Count == 0
                ? "every owner-scoped route carries an authorization requirement"
                : $"routes with no authorization requirement: {string.Join(", ", unprotected)}");

        // An allowlist that outlives the routes it names stops describing anything. If a route
        // is renamed or removed, the exception for it must go too.
        var routes = endpoints.Select(e => Normalise(e.RoutePattern.RawText)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stale = AnonymousRoutes.Where(r => !routes.Contains(Normalise(r))).ToList();

        Check.True(stale.Count == 0,
            stale.Count == 0
                ? $"all {AnonymousRoutes.Length} named anonymous exceptions still exist in the route table"
                : $"named exceptions for routes that no longer exist: {Join(stale)}");
    }

    /// <summary>
    /// The same claim proven over the wire, because metadata says what was declared and a
    /// request says what happens.
    /// </summary>
    public static async Task RunOverHttp(FolioAppFactory app)
    {
        Check.Section("Authorization / anonymous callers over the wire");

        var client = app.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var probes = new (string Method, string Path)[]
        {
            ("GET", "/api/portfolios"),
            ("GET", "/api/media"),
            ("GET", "/api/technologies"),
            ("GET", "/api/tools"),
            ("GET", "/api/tags"),
            ("GET", "/api/audit"),
            ("GET", "/api/outbox"),
            ("GET", "/api/users")
        };

        foreach (var (method, path) in probes)
        {
            var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

            Check.True(response.StatusCode == HttpStatusCode.Unauthorized,
                $"{method} {path} refuses an anonymous caller ({(int)response.StatusCode})");
        }

        // The public surface must stay reachable: default-deny is only correct if it did not
        // also close the front door.
        var open = await client.GetAsync("/api/public/portfolios/no-such-portfolio");

        Check.True(open.StatusCode == HttpStatusCode.NotFound,
            $"the public surface is still anonymous ({(int)open.StatusCode})");
    }

    /// <summary>
    /// The status table is a promise: `module.reason` decides the code, so a new use case gets
    /// the right one for free. It was matched on the whole reason, so `work.block_not_found`
    /// answered 400 while the convention said 404 — a client branching on status was misled by
    /// the one part of the contract that claimed to be mechanical.
    /// </summary>
    public static void ErrorStatusMapping()
    {
        Check.Section("Authorization / error codes map to the status their suffix promises");

        var cases = new (string Code, int Expected)[]
        {
            ("work.block_not_found", 404),
            ("portfolio.not_found", 404),
            ("media.in_use", 409),
            ("portfolio.slug_taken", 409),
            ("sharelink.inactive", 410),
            ("portfolio.forbidden", 403),
            ("auth.required", 401),
            ("user.suspended", 403),
            ("motion.scroll_unexpected", 400),
            ("motion.scroll_required", 400),
            ("work.cover_required", 400)
        };

        foreach (var (code, expected) in cases)
        {
            var status = (Api.Common.ApiResults.Problem(new Domain.Common.Error(code, "probe"))
                as Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult)?.StatusCode;

            Check.True(status == expected, $"{code} answers {expected} (got {status?.ToString() ?? "none"})");
        }
    }

    /// <summary>Route patterns arrive with a leading slash and sometimes a trailing one.</summary>
    private static string Normalise(string? route) =>
        (route ?? string.Empty).Trim('/') is { Length: 0 } ? "/" : (route ?? string.Empty).Trim('/');

    private static bool IsPublic(string? route) =>
        PublicPrefixes.Any(p => Normalise(route).StartsWith(p, StringComparison.OrdinalIgnoreCase));

    private static bool IsDeliberatelyAnonymous(string? route) =>
        AnonymousRoutes.Any(r => string.Equals(Normalise(route), r.Trim('/') is { Length: 0 } ? "/" : r.Trim('/'), StringComparison.OrdinalIgnoreCase));

    private static string Join(IEnumerable<string> values) =>
        string.Join(", ", values) is { Length: > 0 } joined ? joined : "none";
}
