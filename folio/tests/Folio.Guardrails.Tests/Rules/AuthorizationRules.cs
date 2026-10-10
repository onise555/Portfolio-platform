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
        // ARCHITECTURE 11: the public reads are their own group under the version, and carry a
        // stricter compatibility guarantee than the admin zone.
        "api/v1/public/", "s/", "media/", "swagger", "robots.txt", "health"
    };

    /// <summary>
    /// Named one by one rather than matched by prefix, because each is a deliberate hole and a
    /// prefix would quietly cover the next route added beside it. Signing in cannot require
    /// being signed in; changing a password can, and does.
    /// </summary>
    private static readonly string[] AnonymousRoutes =
    {
        "/",
        "api/v1/auth/login", "api/v1/auth/logout", "api/v1/auth/me",
        "api/v1/auth/forgot-password", "api/v1/auth/reset-password",

        // The address confirmation link. Opened from a mail client, often in a browser that has
        // never signed in; the token is the authorization, single use and a day long, like the
        // reset link beside it.
        "api/v1/auth/confirm-email",
        "api/v1/users",

        // The assistant. A visitor has no account and SPEC 16.2 says their memory lives only
        // inside the session, so there is no principal for a policy to check. Authorization is
        // the session key instead: minted with the conversation, held only by the caller, and
        // compared on every later call - so a conversation id on its own reads nothing.
        //
        // The owner's face is reached through these same routes, and is granted by ownership of
        // the portfolio rather than requested: StartConversationHandler decides the face from
        // the actor, so a visitor cannot ask for the copilot that can change things.
        "api/v1/assistant/conversations",
        "api/v1/assistant/conversations/{conversationId:guid}",
        "api/v1/assistant/conversations/{conversationId:guid}/messages",
        "api/v1/assistant/conversations/{conversationId:guid}/messages/stream",
        "api/v1/assistant/conversations/{conversationId:guid}/confirm",
        "api/v1/assistant/conversations/{conversationId:guid}/reject",
        "api/v1/assistant/conversations/{conversationId:guid}/handoff",

        // Signing in with a passkey. Anonymous by necessity - it is the call that establishes who
        // the caller is - and it names no account on purpose, so it cannot be used to probe which
        // addresses are registered. Registering, listing and removing a passkey all require a
        // session and carry a policy.
        "api/v1/auth/passkeys/login/begin",
        "api/v1/auth/passkeys/login/complete",

        // One theme by id, read only. A published portfolio carries a ThemeId and nothing that
        // resolves it, so with a login required here a visitor could not draw the page they were
        // looking at. GetThemeQuery decides who sees what: published is public, a draft is its
        // owner's and answers not-found to everybody else.
        //
        // Written with the method because the first version of this entry was not, and it
        // silently exempted PUT and DELETE on the same path - an exception that covered three
        // times what it was meant to.
        "GET api/v1/themes/{themeId:guid}",

        // Telegram's webhook. Telegram holds no session here, so the authorization is the secret
        // token it was given at setWebhook and echoes on every update: a missing or wrong one is
        // refused 401, and no token configured means the route answers 404. Whatever gets past
        // that is still only honoured when it comes from the chat the owner connected.
        "POST api/v1/telegram/webhook",

        // The pipeline's webhook. A GitHub Actions runner holds no session; the authorization is
        // an HMAC of the body under Ops:WebhookSecret, the way GitHub signs its own deliveries.
        // Refused 401 without it, 404 when no secret is configured.
        "POST api/v1/ops/build-failed",

        // The error catalogue. Anonymous because it is the contract, not the data: it lists the
        // codes the API can answer with and what each means, and a caller learns nothing from the
        // list that they would not learn by making the request and reading the answer. Requiring a
        // login to read a published contract would only stop the people writing clients against it.
        "GET api/v1/errors",

        // Whether first-run setup is open. Asked by a login page before anybody can sign in,
        // and it answers one bit that POST /users would reveal anyway: is there an account yet.
        "GET api/v1/auth/setup"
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
            .Where(e => !IsDeliberatelyAnonymous(e.RoutePattern.RawText, MethodOf(e)))
            .ToList();

        Check.True(owner.Count > 40, $"{owner.Count} routes are owner-scoped and must refuse an anonymous caller");

        var unprotected = owner
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is null)
            .Select(e => $"{MethodOf(e)} {Normalise(e.RoutePattern.RawText)}")
            .Distinct()
            .ToList();

        Check.True(unprotected.Count == 0,
            unprotected.Count == 0
                ? "every owner-scoped route carries an authorization requirement"
                : $"routes with no authorization requirement: {string.Join(", ", unprotected)}");

        // An allowlist that outlives the routes it names stops describing anything. If a route
        // is renamed or removed, the exception for it must go too.
        var routes = endpoints
            .SelectMany(e => new[]
            {
                Normalise(e.RoutePattern.RawText),
                $"{MethodOf(e)} {Normalise(e.RoutePattern.RawText)}",
            })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var stale = AnonymousRoutes.Where(r => !routes.Contains(Bare(r))).ToList();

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
            ("GET", "/api/v1/portfolios"),
            ("GET", "/api/v1/media"),
            ("GET", "/api/v1/technologies"),
            ("GET", "/api/v1/tools"),
            ("GET", "/api/v1/tags"),
            ("GET", "/api/v1/audit"),
            ("GET", "/api/v1/outbox"),
            ("GET", "/api/v1/users")
        };

        foreach (var (method, path) in probes)
        {
            var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

            Check.True(response.StatusCode == HttpStatusCode.Unauthorized,
                $"{method} {path} refuses an anonymous caller ({(int)response.StatusCode})");
        }

        // The public surface must stay reachable: default-deny is only correct if it did not
        // also close the front door.
        var open = await client.GetAsync("/api/v1/public/portfolios/no-such-portfolio");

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
            ("work.cover_required", 400),
            ("outbox.not_found", 404),
            ("outbox.already_processed", 409),
            ("outbox.redacted", 409),
            ("user.owns_portfolio", 409),
            ("user.self_delete", 400),
            ("user.last_administrator", 409),
            ("auth.confirmation_required", 400),
            ("http.rate_limited", 429)
        };

        foreach (var (code, expected) in cases)
        {
            var status = (Api.Common.ApiResults.Problem(new Domain.Common.Error(code, "probe"))
                as Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult)?.StatusCode;

            Check.True(status == expected, $"{code} answers {expected} (got {status?.ToString() ?? "none"})");
        }
    }

    /// <summary>
    /// A handler that is given an actor has to do something with it.
    ///
    /// <para>Everything above proves the route table is default-deny, and every route that leaked
    /// passed it. <c>GetMediaAssetQuery</c> and <c>GetThemeQuery</c> sat behind
    /// <c>RequireAuthorization()</c> and took no actor at all, so any second signed-in account
    /// could read another owner's alt text, licence, and the storage key their file is served
    /// from. Authentication was declared, enforced, and proven. Ownership was never asked for, and
    /// nothing anywhere noticed, because a missing check looks exactly like a handler that had
    /// nothing to check.</para>
    ///
    /// <para>ARCHITECTURE 09 asks for this in one place. It cannot be a decorator - ownership is
    /// not a property of an actor but a relationship between an actor and a particular row, and
    /// only the handler knows which row - so it is the next best thing: read every handler whose
    /// message carries an <c>ActorId</c> and fail when the body never uses it to decide
    /// anything.</para>
    ///
    /// <para>Two shapes count, because two are real. A handler can <b>check</b> - ask whether this
    /// actor owns this row and refuse if not - or it can <b>scope</b>, passing the actor into the
    /// query as the filter so rows belonging to anyone else are never loaded.
    /// <c>ListPortfoliosHandler</c> is the second kind and cannot leak: it never asks for anything
    /// that could.</para>
    /// </summary>
    public static void EveryActorIsUsed()
    {
        Check.Section("Authorization / every actor is used to decide something");

        var root = ApplicationRoot();

        if (root is null)
        {
            Check.True(false, "the application sources are on disk to be read");
            return;
        }

        var unguarded = new List<string>();
        var read = 0;

        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);

            foreach (System.Text.RegularExpressions.Match message in CarriesActor.Matches(source))
            {
                var name = message.Groups[1].Value;
                var body = HandlerBody(source, name);

                if (body is null) continue;

                read++;

                if (Checks.IsMatch(body) || Scopes.IsMatch(body)) continue;

                unguarded.Add($"{name} ({Path.GetFileName(file)})");
            }
        }

        // A pattern that stops matching would empty the failure list and read as a pass. The floor
        // is the guard against the rule quietly measuring nothing.
        Check.True(read > 40,
            $"the rule found handlers to read at all - {read} take an actor");

        Check.True(unguarded.Count == 0,
            unguarded.Count == 0
                ? $"and all {read} either check ownership or scope the query by it"
                : "handed an actor and never using it to decide anything: "
                  + string.Join(", ", unguarded.OrderBy(u => u)));
    }

    /// <summary>
    /// The actor is compared against something owned. Every marker names ownership out loud - a
    /// guard list broad enough to be satisfied by accident is a guard list that catches nothing.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex Checks = new(
        @"\w*Access\.\w+|ActorOf\(|RequireActive|OwnerId\s*[=!]=|OwnerId\.Value\s*[=!]=|\.Owns\(|IsOwnedBy",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// The actor is the filter rather than the subject of a comparison: nothing belonging to
    /// anybody else is ever loaded, so there is nothing to refuse.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex Scopes = new(
        @"ByOwner\(|ForOwner\(|ForActor\(",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>A message whose first business is an actor's identity.</summary>
    private static readonly System.Text.RegularExpressions.Regex CarriesActor = new(
        @"record\s+(\w+(?:Query|Command))\([^)]*?Guid\??\s+ActorId",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// The handler answering a given message, from its declaration to the next top-level type.
    /// Source rather than reflection: a method body is not visible to reflection, and a call made
    /// through an interface would not be visible either way.
    /// </summary>
    private static string? HandlerBody(string source, string message)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            source,
            @"class\s+\w+\s*:\s*I(?:Query|Command)Handler<"
                + System.Text.RegularExpressions.Regex.Escape(message)
                + @"\b.*?(?=\n(?:public|internal)\s+(?:sealed\s+)?(?:class|record)|\Z)",
            System.Text.RegularExpressions.RegexOptions.Singleline);

        return match.Success ? match.Value : null;
    }

    /// <summary>The solution sits in <c>folio/</c>; the handlers sit under <c>src/</c>.</summary>
    private static string? ApplicationRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;

        if (directory is null) return null;

        var source = Path.Combine(directory.FullName, "src", "Folio.Application");
        return Directory.Exists(source) ? source : null;
    }

    /// <summary>Route patterns arrive with a leading slash and sometimes a trailing one.</summary>
    private static string Normalise(string? route) =>
        (route ?? string.Empty).Trim('/') is { Length: 0 } ? "/" : (route ?? string.Empty).Trim('/');

    private static bool IsPublic(string? route) =>
        PublicPrefixes.Any(p => Normalise(route).StartsWith(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The verb an endpoint answers, or <c>ANY</c> when it does not say. Route patterns are
    /// per-method in the table, so an exception can be as narrow as the hole it describes.
    /// </summary>
    private static string MethodOf(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IHttpMethodMetadata>()?.HttpMethods is { Count: 1 } methods
            ? methods[0]
            : "ANY";

    /// <summary>
    /// An entry is either a path, which exempts every method on it, or a method and a path, which
    /// exempts exactly one. Both forms are compared in their normalised shape.
    /// </summary>
    private static string Bare(string entry)
    {
        var parts = entry.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);

        return parts.Length == 2 && parts[0].All(char.IsUpper)
            ? $"{parts[0]} {Normalise(parts[1])}"
            : Normalise(entry);
    }

    private static bool IsDeliberatelyAnonymous(string? route, string method) =>
        AnonymousRoutes.Any(r =>
            string.Equals(Bare(r), Normalise(route), StringComparison.OrdinalIgnoreCase)
            || string.Equals(Bare(r), $"{method} {Normalise(route)}", StringComparison.OrdinalIgnoreCase));

    private static string Join(IEnumerable<string> values) =>
        string.Join(", ", values) is { Length: > 0 } joined ? joined : "none";
}
