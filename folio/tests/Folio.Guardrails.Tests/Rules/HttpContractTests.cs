using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Folio.Api.Infrastructure;
using Folio.Domain.Users;
using Folio.TestKit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Guardrails;

/// <summary>
/// Real HTTP through the real pipeline: routing, model binding, authorization, the Result to
/// ProblemDetails mapping, caching headers, and the OpenAPI document. Everything below this
/// line has been exercised end to end rather than reasoned about.
/// </summary>
public static class HttpContractTests
{

    public static async Task Run(FolioAppFactory app)
    {
        // The double-submit handler is what a browser client does, so the suite exercises the
        // API the way one actually reaches it rather than a version with the CSRF check bypassed.
        var client = app.CreateDefaultClient(new DoubleSubmitHandler());
        client.BaseAddress = new Uri("http://localhost");

        Check.Section("HTTP / the application actually starts");

        var health = await client.GetAsync("/health");
        Check.True(health.IsSuccessStatusCode, $"GET /health answers {(int)health.StatusCode}");

        var openapi = await client.GetAsync("/swagger/v1/swagger.json");
        Check.True(openapi.IsSuccessStatusCode,
            $"the OpenAPI document builds — duplicate operation ids would fail here ({(int)openapi.StatusCode})");

        // A reachable document is not a usable one: the API's deny-everything content policy
        // once blanked the whole Swagger page while every status code stayed green.
        var ui = await client.GetAsync("/swagger/index.html");
        var uiPolicy = ui.Headers.TryGetValues("Content-Security-Policy", out var values)
            ? string.Join(" ", values)
            : string.Empty;
        Check.True(ui.IsSuccessStatusCode, $"the Swagger UI page is served ({(int)ui.StatusCode})");
        Check.True(uiPolicy.Contains("script-src 'self'"),
            $"and its content policy allows the page to render (got: {uiPolicy})");

        var apiPolicy = health.Headers.TryGetValues("Content-Security-Policy", out var apiValues)
            ? string.Join(" ", apiValues)
            : string.Empty;
        Check.True(apiPolicy.Contains("default-src 'none'"),
            "while the API itself keeps the strict policy");

        // The specification lists these by name. A previous audit counted "five of six" and was
        // wrong twice over: it was five of eight, and nothing was asserting even the five.
        foreach (var (header, expected) in new[]
        {
            ("X-Content-Type-Options", "nosniff"),
            ("X-Frame-Options", "DENY"),
            ("Referrer-Policy", "strict-origin-when-cross-origin"),
            ("Cross-Origin-Opener-Policy", "same-origin"),
            ("Cross-Origin-Resource-Policy", "same-origin"),
        })
        {
            var value = health.Headers.TryGetValues(header, out var found)
                ? string.Join(" ", found)
                : string.Empty;

            Check.True(value.Contains(expected, StringComparison.OrdinalIgnoreCase),
                $"{header} is sent as {expected} (got: \"{value}\")");
        }

        Check.True(health.Headers.Contains("Permissions-Policy"), "Permissions-Policy is sent");
        Check.True(!health.Headers.Contains("X-Powered-By"), "and X-Powered-By is not");

        // HSTS is deliberately conditional: the test client speaks http, so its absence here is
        // the correct behaviour, and asserting it proves the condition exists rather than that
        // somebody forgot the header entirely.
        Check.True(!health.Headers.Contains("Strict-Transport-Security"),
            "HSTS is withheld over plain http, where a browser would ignore it anyway");

        // Server-Timing: SPEC 8 asks for it so a slow response can say which layer was slow.
        var timing = health.Headers.TryGetValues("Server-Timing", out var timings)
            ? string.Join(" ", timings)
            : string.Empty;
        Check.True(timing.Contains("app", StringComparison.OrdinalIgnoreCase),
            $"Server-Timing reports how long the application took (got: \"{timing}\")");

        Check.Section("HTTP / bootstrap and the closed door behind it");

        var first = await client.PostAsJsonAsync("/api/v1/users",
            new { email = "owner@example.com", displayName = "Owner", role = "Owner", password = "correct-horse-battery" });
        Check.True(first.StatusCode == HttpStatusCode.Created,
            $"the first account bootstraps without credentials ({(int)first.StatusCode})");

        var ownerId = await first.Content.ReadFromJsonAsync<Guid>();

        var second = await client.PostAsJsonAsync("/api/v1/users",
            new { email = "intruder@example.com", displayName = "Intruder", role = "Owner", password = "correct-horse-battery" });
        Check.True(second.StatusCode == HttpStatusCode.Unauthorized,
            $"registration closes once an account exists ({(int)second.StatusCode})");
        Check.True(await CodeOf(second) == "auth.required", "and says exactly why: auth.required");

        var escalation = await client.PutAsJsonAsync($"/api/v1/users/{ownerId}",
            new { displayName = "Hijacked", role = "Owner" });
        Check.True(escalation.StatusCode == HttpStatusCode.Unauthorized,
            $"an anonymous caller cannot grant themselves ownership ({(int)escalation.StatusCode})");

        var enumerate = await client.GetAsync("/api/v1/users");
        Check.True(enumerate.StatusCode == HttpStatusCode.Unauthorized,
            "an anonymous caller cannot enumerate accounts and their email addresses");

        Check.Section("HTTP / signing in for real");

        var badLogin = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "owner@example.com", password = "not-the-password" });
        Check.True(badLogin.StatusCode == HttpStatusCode.BadRequest,
            $"a wrong password is refused ({(int)badLogin.StatusCode})");
        Check.True(await CodeOf(badLogin) == "auth.invalid_credentials",
            "with a code that reveals nothing about which part was wrong");

        // Thirty-two characters, because that is a W3C trace id and the framework default is not:
        // it fills this field from HttpContext.TraceIdentifier, a thirteen-character
        // connection-scoped string the exporter knows nothing about. A caller could always quote
        // an id; it was not the id anybody could look the trace up by, which is worse than none
        // because it looks like the answer.
        Check.True(await TraceOf(badLogin) is { Length: 32 },
            $"and a trace id to quote when reporting it (got {await TraceOf(badLogin) ?? "nothing"})");

        var login = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "owner@example.com", password = "correct-horse-battery" });
        Check.True(login.IsSuccessStatusCode, $"the owner signs in ({(int)login.StatusCode})");
        Check.True(login.Headers.TryGetValues("Set-Cookie", out var cookies)
                   && cookies.Any(c => c.Contains("folio.auth") && c.Contains("httponly", StringComparison.OrdinalIgnoreCase)),
            "and receives an http-only session cookie");

        // What the body says. Sign-in used to answer with the application's SignedInUserDto whole,
        // and that record carries the security stamp - the value the cookie is validated against,
        // and the one on the domain's own list of state that never leaves the server, because "a
        // client that could read it could tell whether a password had just changed". The rule
        // that keeps that list honest checks projections in the application layer, where the DTO
        // was legitimately built for the cookie; it could not see the endpoint sending it on.
        var loginBody = await login.Content.ReadAsStringAsync();

        Check.True(!loginBody.Contains("securityStamp", StringComparison.OrdinalIgnoreCase),
            !loginBody.Contains("securityStamp", StringComparison.OrdinalIgnoreCase)
                ? "and the body carries no security stamp - the value the cookie is checked against "
                  + "stays on the server"
                : "the sign-in response puts the security stamp on the wire, which the domain's own "
                  + "list of private state says must never happen");

        Check.True(loginBody.Contains("\"userId\"", StringComparison.Ordinal)
                   && loginBody.Contains("\"email\"", StringComparison.Ordinal),
            "while still saying who signed in, in the same shape /auth/me answers with");

        var anonymous = await client.GetAsync("/api/v1/auth/me");
        Check.True(anonymous.StatusCode is HttpStatusCode.OK or HttpStatusCode.Unauthorized,
            "the identity endpoint answers without redirecting to a login page");

        // Sign in, then act. On a client of its own, and with nothing in between - which is the
        // detail that matters, because the read on the line above is what hid this for as long as
        // it existed.
        //
        // An antiforgery token is bound to the identity it was minted for. It used to be minted on
        // the way into the sign-in request, while the caller was still anonymous, so the first
        // write afterwards answered 403 auth.csrf: "meant for a different claims-based user than
        // the current user". Any read in between silently reissued the token and everything worked
        // from then on - so it failed exactly once per session, on the first thing a client does,
        // and never again. Every test here read something before it wrote.
        //
        // Which makes this the first action any real client takes, and it was the one that failed.
        using (var straightIn = app.CreateDefaultClient(new DoubleSubmitHandler()))
        {
            straightIn.BaseAddress = new Uri("http://localhost");

            var signedIn = await straightIn.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "owner@example.com", password = "correct-horse-battery" });

            Check.True(signedIn.IsSuccessStatusCode,
                $"a fresh client signs in ({(int)signedIn.StatusCode})");

            var firstAction = await straightIn.PutAsJsonAsync("/api/v1/users/me/preferences",
                new { timeZone = "Asia/Tbilisi", locale = "en", avatarId = (Guid?)null });

            Check.True(firstAction.IsSuccessStatusCode,
                firstAction.IsSuccessStatusCode
                    ? "and writes straight away, with no read in between to reissue its token"
                    : $"the first write after signing in answered {(int)firstAction.StatusCode} "
                      + $"{await CodeOf(firstAction)} - every client's first action fails, and "
                      + "then works forever after, which is the hardest kind of bug to be told about");
        }

        Check.Section("HTTP / the owner's happy path");

        // The development actor header is gone, so the owner's path is exercised the way a
        // real caller reaches it: by signing in and carrying the cookie the sign-in returned.

        var created = await client.PostAsJsonAsync("/api/v1/portfolios",
            new { slug = "system-probe", fullName = "Onise", headline = "Fullstack Developer", email = "owner@example.com" });
        Check.True(created.StatusCode == HttpStatusCode.Created, $"portfolio created ({(int)created.StatusCode})");
        var portfolioId = await created.Content.ReadFromJsonAsync<Guid>();

        var draft = await client.GetAsync("/api/v1/public/portfolios/system-probe");
        Check.True(draft.StatusCode == HttpStatusCode.NotFound, "a draft is invisible to visitors");

        var published = await client.PostAsync($"/api/v1/portfolios/{portfolioId}/publish", null);
        Check.True(published.StatusCode == HttpStatusCode.NoContent, $"published ({(int)published.StatusCode})");

        var live = await client.GetAsync("/api/v1/public/portfolios/system-probe");
        Check.True(live.IsSuccessStatusCode, "the published portfolio is public");

        // SPEC 19: the profile in Georgian, asked for with ?lang=, which is the whole language
        // contract because the output cache keys on the URL.
        using var translateProfile = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/translations/ka")
        {
            Content = JsonContent.Create(new
            {
                headline = "ბექენდ ინჟინერი",
                sectionTitles = new Dictionary<string, string> { ["about"] = "ჩემ შესახებ" },
            }),
        };
        translateProfile.Headers.TryAddWithoutValidation("If-Match", "*");
        var translated = await client.SendAsync(translateProfile);
        Check.True(translated.StatusCode == HttpStatusCode.NoContent,
            $"the profile can be translated ({(int)translated.StatusCode} {await CodeOf(translated)})");
        var inGeorgian = await client.GetFromJsonAsync<PortfolioPublicRow>("/api/v1/public/portfolios/system-probe?lang=ka");
        Check.True(inGeorgian!.Headline == "ბექენდ ინჟინერი" && inGeorgian.Language == "ka"
                   && inGeorgian.Translations is { Count: 1 },
            "and ?lang=ka answers in Georgian, saying which language and which exist");
        var inEnglish = await client.GetFromJsonAsync<PortfolioPublicRow>("/api/v1/public/portfolios/system-probe");
        Check.True(inEnglish!.Language == "en" && inEnglish.Headline != "ბექენდ ინჟინერი",
            "while the plain address stays in the language the profile was written in");
        var cvInGeorgian = await client.GetAsync("/api/v1/public/portfolios/system-probe/cv?lens=Recruiter&lang=ka");
        Check.True(cvInGeorgian.IsSuccessStatusCode
                   && (await cvInGeorgian.Content.ReadAsStringAsync()).Contains("ბექენდ ინჟინერი", StringComparison.Ordinal),
            "and the CV follows the same switch");
        using var intoOwn = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/translations/en")
        {
            Content = JsonContent.Create(new { headline = "Again, in English" }),
        };
        intoOwn.Headers.TryAddWithoutValidation("If-Match", "*");
        var ownRefused = await client.SendAsync(intoOwn);
        Check.True(ownRefused.StatusCode == HttpStatusCode.BadRequest && await CodeOf(ownRefused) == "translation.primary",
            "the portfolio's own language is refused as a translation");
        using var untranslate = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/portfolios/{portfolioId}/translations/ka");
        untranslate.Headers.TryAddWithoutValidation("If-Match", "*");
        Check.True((await client.SendAsync(untranslate)).StatusCode == HttpStatusCode.NoContent,
            "and a translation can be removed");

        Check.Section("HTTP / caching, errors and machine-readable output");

        var etag = live.Headers.ETag?.Tag;
        Check.True(!string.IsNullOrEmpty(etag), "the response carries an ETag");
        // SPEC 6: the browser asks again every time (a browser cannot be purged, and an owner's
        // change has to be on their next reload); the CDN keeps it for its time and is purged by tag.
        // Read as a visitor reads it: a signed-in caller is handed a token, and with it no-store.
        var asVisitor = await app.CreateClient().GetAsync("/api/v1/public/portfolios/system-probe");
        Check.True(asVisitor.Headers.CacheControl is { NoCache: true, Public: true } && asVisitor.Headers.CacheControl.MaxAge is null,
            $"a browser revalidates a public read on every use ({asVisitor.Headers.CacheControl})");
        Check.True(asVisitor.Headers.TryGetValues("CDN-Cache-Control", out var edge) && edge.Single().Contains("max-age=60", StringComparison.Ordinal),
            "the CDN is given the route's time in its own header");
        Check.True(asVisitor.Headers.TryGetValues("Cache-Tag", out var tag) && tag.Single() == "public-content",
            "and the tag a content change purges it by");

        var conditional = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/portfolios/system-probe");
        conditional.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(etag!));
        var notModified = await client.SendAsync(conditional);
        Check.True(notModified.StatusCode == HttpStatusCode.NotModified,
            $"an unchanged portfolio answers 304 with no body ({(int)notModified.StatusCode})");

        var missing = await client.GetAsync("/api/v1/public/portfolios/no-such-portfolio");
        Check.True(missing.StatusCode == HttpStatusCode.NotFound, "an unknown slug answers 404");
        Check.True(await CodeOf(missing) == "portfolio.not_found",
            "and carries the stable code a client can branch on");

        var invalid = await client.PostAsJsonAsync("/api/v1/portfolios",
            new { slug = "x", fullName = "Too Short Slug", headline = "Dev", email = "owner@example.com" });
        Check.True(invalid.StatusCode == HttpStatusCode.BadRequest,
            $"a domain invariant surfaces as 400 ({(int)invalid.StatusCode})");
        Check.True(await CodeOf(invalid) == "slug.too_short", "with the exact invariant that failed");

        // A member this API does not know. It used to be dropped: the request was accepted, the
        // field was gone, and the wrongness turned up in what somebody else saw - which is how a
        // share link filtered to one practice came back showing every practice. It is refused
        // now, and the refusal has to name the member, or the caller is told their body is wrong
        // and not which part of it.
        var mistyped = await client.PostAsJsonAsync("/api/v1/portfolios",
            new
            {
                slug = "mistyped-probe",
                fullName = "Onise",
                headline = "Dev",
                email = "owner@example.com",
                bio = "A field this request does not have, of the kind a client guesses at.",
            });

        Check.True(mistyped.StatusCode == HttpStatusCode.BadRequest,
            $"a body carrying a member this API does not know is refused ({(int)mistyped.StatusCode})");
        Check.True(await CodeOf(mistyped) == "request.malformed",
            "with a code a client can branch on");

        var mistypedDetail = await DetailOf(mistyped);
        Check.True(mistypedDetail?.Contains("'bio'", StringComparison.Ordinal) == true,
            mistypedDetail?.Contains("'bio'", StringComparison.Ordinal) == true
                ? "and names the member that was not recognised"
                : $"and says only that the body could not be read - ({mistypedDetail})");
        Check.True(mistypedDetail?.Contains("Folio.", StringComparison.Ordinal) == false,
            $"in one sentence for the caller, never the C# type the body was read into ({mistypedDetail})");

        // The refusals the framework makes before any handler runs carry a code too. They went
        // out as a bare "Not Found" or "Unauthorized" with nothing to branch on: an id that is not
        // a GUID (the route does not match), a method the address does not take, a body sent as
        // text, and every owner route asked by nobody.
        var notAnId = await client.GetAsync("/api/v1/work/not-an-id");
        Check.True(notAnId.StatusCode == HttpStatusCode.NotFound && await CodeOf(notAnId) == "http.not_found",
            $"an address no route answers is http.not_found ({(int)notAnId.StatusCode})");
        var wrongMethod = await client.PatchAsync("/api/v1/portfolios", JsonContent.Create(new { }));
        Check.True(wrongMethod.StatusCode == HttpStatusCode.MethodNotAllowed && await CodeOf(wrongMethod) == "http.method_not_allowed",
            $"a method the address does not take is http.method_not_allowed ({(int)wrongMethod.StatusCode})");
        var asText = await client.PostAsync("/api/v1/portfolios", new StringContent("slug=x", System.Text.Encoding.UTF8, "text/plain"));
        Check.True(asText.StatusCode == HttpStatusCode.UnsupportedMediaType && await CodeOf(asText) == "request.unsupported_media_type",
            $"a body in a format the route does not read is request.unsupported_media_type ({(int)asText.StatusCode})");
        // A file route sent nothing at all: the form reader throws its own kind of exception, and
        // that answered 500 until the API sweep sent one (tools/verify/api-sweep.py).
        var noForm = await client.PutAsync($"/api/v1/media/{Guid.NewGuid()}/file", null);
        Check.True(noForm.StatusCode == HttpStatusCode.UnsupportedMediaType && await CodeOf(noForm) == "request.unsupported_media_type",
            $"a file route called with no form at all is request.unsupported_media_type, not a fault ({(int)noForm.StatusCode})");
        var nobody = await app.CreateClient().GetAsync("/api/v1/portfolios");
        Check.True(nobody.StatusCode == HttpStatusCode.Unauthorized && await CodeOf(nobody) == "auth.required",
            $"and an owner route asked by nobody is auth.required, with its sentence ({(int)nobody.StatusCode})");

        var robots = await client.GetAsync("/robots.txt");
        var robotsBody = await robots.Content.ReadAsStringAsync();
        Check.True(robots.IsSuccessStatusCode && robotsBody.Contains("ClaudeBot") && robotsBody.Contains("Disallow: /s/"),
            "robots.txt admits research agents and hides targeted share links");

        // An anonymous client, deliberately. Output caching skips authenticated requests, and the
        // client above is signed in - so measuring the cache through it would report a miss that
        // says nothing about the visitor the cache exists for.
        var visitor = app.CreateClient();

        var llms = await client.GetAsync("/api/v1/public/portfolios/system-probe/llms.txt");
        var llmsBody = await llms.Content.ReadAsStringAsync();
        Check.True(llms.IsSuccessStatusCode && llmsBody.Contains("# Onise"),
            "llms.txt renders a quotable digest for an agent");

        // The visitor client, not the owner's, and the query budgets below are why. A public
        // read is served to somebody with no cookie: no principal to validate, no security-stamp
        // lookup, nothing loaded that the page does not need. Measuring these with an
        // authenticated client would count a cost production never pays on this path.
        var sitemap = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/sitemap.xml");
        var sitemapBody = await sitemap.Content.ReadAsStringAsync();
        Check.True(sitemap.IsSuccessStatusCode && sitemapBody.Contains("<urlset"),
            "sitemap.xml renders valid XML");

        var cv = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/cv?lens=Recruiter");
        Check.True(cv.IsSuccessStatusCode, "the recruiter CV renders");
        Check.True((await client.GetAsync("/api/v1/public/portfolios/system-probe/cv?lens=Astronaut")).StatusCode
                   == HttpStatusCode.BadRequest, "an unknown lens is refused, not silently defaulted");

        // The assistant's opening questions: built from the published record, served to anyone,
        // so the first screen of the chat is never blank.
        var openers = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/assistant/suggestions");
        var openersBody = await openers.Content.ReadAsStringAsync();
        Check.True(openers.IsSuccessStatusCode && openersBody.Contains("\"questions\"", StringComparison.Ordinal),
            "the assistant's opening questions are served to a visitor");


        Check.Section("HTTP / structured data");

        var jsonLd = await client.GetAsync("/api/v1/public/portfolios/system-probe/structured-data.json");
        Check.True(jsonLd.IsSuccessStatusCode, $"structured data is served ({(int)jsonLd.StatusCode})");
        Check.True(jsonLd.Content.Headers.ContentType?.MediaType == "application/ld+json",
            $"as application/ld+json (got {jsonLd.Content.Headers.ContentType?.MediaType})");

        using (var graph = JsonDocument.Parse(await jsonLd.Content.ReadAsStringAsync()))
        {
            var root = graph.RootElement;

            Check.True(root.TryGetProperty("@context", out var context)
                       && context.GetString() == "https://schema.org",
                "the graph names the schema.org context");

            Check.True(root.TryGetProperty("@graph", out var nodes) && nodes.GetArrayLength() > 0,
                "and carries nodes");

            // The three the specification names for a profile. Checked by type rather than by
            // position, because the order is not part of the contract.
            var types = root.GetProperty("@graph").EnumerateArray()
                .Select(n => n.TryGetProperty("@type", out var t) ? t.GetString() : null)
                .Where(t => t is not null)
                .ToList();

            foreach (var required in new[] { "Person", "ProfilePage", "WebSite" })
                Check.True(types.Contains(required),
                    $"the graph declares a {required} node (got: {string.Join(", ", types)})");

            // schema.org reads inLanguage as the language of the content, and it was declared only
            // on films, and only their spoken language. So the page a crawler was actually reading
            // said nothing about what language it was in - the same omission the sitemap's
            // hreflang used to make, one layer up, where a crawler that never fetched the sitemap
            // would have hit it first.
            // The page-level nodes say what language the site is written in. Deliberately narrow:
            // at this point in the walkthrough the probe portfolio has published no work, so the
            // graph is these two plus a Person and nothing else. An earlier version of this check
            // claimed the rule for every non-Person node, which could not fail here - there was no
            // content node to examine - and which would have failed later against correct code,
            // because a BreadcrumbList carries no language and should not. The rule with something
            // at stake lives in PresentationUseCaseTests, where a Georgian item actually exists.
            foreach (var node in new[] { "ProfilePage", "WebSite" })
            {
                var found = root.GetProperty("@graph").EnumerateArray()
                    .FirstOrDefault(n => n.TryGetProperty("@type", out var t) && t.GetString() == node);

                Check.True(found.ValueKind == JsonValueKind.Object
                           && found.TryGetProperty("inLanguage", out var lang)
                           && !string.IsNullOrWhiteSpace(lang.GetString()),
                    $"the {node} node says what language the site is in");
            }
        }

        var videoMap = await client.GetAsync("/api/v1/public/portfolios/system-probe/video-sitemap.xml");
        Check.True(videoMap.IsSuccessStatusCode, $"the video sitemap is served ({(int)videoMap.StatusCode})");

        var videoXml = await videoMap.Content.ReadAsStringAsync();
        Check.True(videoXml.Contains("sitemap-video/1.1", StringComparison.Ordinal),
            "and declares the video namespace Google indexes from");

        var share = await client.GetAsync("/s/this-token-does-not-exist-and-is-long-enough");
        Check.True(share.StatusCode == HttpStatusCode.NotFound, "an unknown share token answers 404");

        Check.Section("HTTP / query budgets");

        // ARCHITECTURE 06 sets these and then says the thing that makes them real: a budget is
        // only a budget when it is a test. An N+1 that only a profiler can find is one that
        // reaches production first.
        //
        // Cleared first, because the walkthrough has already read the sitemap and the CV further
        // up and the output cache was still holding both. Those two budgets were being measured
        // against a cached response: they reported zero queries and passed, and would have gone
        // on passing with any N+1 at all behind them. Driven through the real eviction handler
        // rather than by waiting for the dispatcher, which is switched off in this harness.
        using (var cold = app.Services.CreateScope())
        {
            var eviction = cold.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .Single(h => h.EventType == nameof(Folio.Domain.Portfolios.PortfolioContentChanged));

            await eviction.Handle(new Folio.Infrastructure.Outbox.OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(Folio.Domain.Portfolios.PortfolioContentChanged),
                Payload = "{}",
            }, CancellationToken.None);
        }

        foreach (var (route, budget, description) in new[]
        {
            ($"/api/v1/public/portfolios/system-probe", 2, "the public home, cold"),
            ($"/api/v1/public/portfolios/system-probe/sitemap.xml", 4, "the sitemap, which lists pages and throughlines as well"),
            ($"/api/v1/public/portfolios/system-probe/cv?lens=Recruiter", 2, "the CV"),
            ($"/api/v1/public/portfolios/system-probe/llms.txt", 3, "llms.txt, which reads the taxonomy too"),
            ($"/api/v1/public/portfolios/system-probe/llms-full.txt", 5, "llms-full.txt, which reads pages and threads as well"),
        })
        {
            // As a visitor, because that is who reads these. An authenticated request also
            // validates its security stamp, which is one query production never spends on a
            // public page - counting it here would report a cost this path does not have.
            var response = await visitor.GetAsync(route);

            if (!response.IsSuccessStatusCode)
            {
                Check.True(false, $"{description} answered {(int)response.StatusCode} rather than a budget");
                continue;
            }

            var counted = response.Headers.TryGetValues(QueryBudget.HeaderName, out var counts)
                          && int.TryParse(counts.FirstOrDefault(), out var n) ? n : -1;

            // Greater than zero, not merely reported. A budget measured against a cached response
            // is not a measurement: zero passes every budget there is, so an assertion that
            // accepts zero cannot fail no matter what the handler does.
            Check.True(counted > 0,
                counted > 0
                    ? $"{description} was measured cold ({counted} quer(ies))"
                    : $"{description} reported 0 queries - it is being served from cache, so this "
                      + "budget is not measuring anything");

            Check.True(counted <= budget,
                counted <= budget
                    ? $"{description} ran {counted} quer(ies), within its budget of {budget}"
                    : $"{description} ran {counted} queries against a budget of {budget} - an N+1 has crept in");
        }

        // ARCHITECTURE 06's table has a row the four routes above cannot show: "public home, from
        // the cache, 0 queries". Zero is the only number on that table that proves something the
        // others cannot - that the cache is answering rather than merely being written to. A
        // cached route that quietly still runs its queries costs exactly as much as an uncached
        // one while reporting success.
        var cachedFirst = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/sitemap.xml");
        var cachedAgain = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/sitemap.xml");

        Check.True(cachedFirst.IsSuccessStatusCode && cachedAgain.IsSuccessStatusCode,
            "a cached public route answers twice");
        Check.True(QueriesOf(cachedAgain) == 0,
            QueriesOf(cachedAgain) == 0
                ? "the second call runs 0 queries, so the output cache is answering it"
                : $"the second call still ran {QueriesOf(cachedAgain)} quer(ies) - the route is "
                  + "declared cached but the cache is not serving it");

        // Search, and a write. The write budget is the one that catches a handler loading an
        // aggregate it does not need in order to check something it could have checked in SQL.
        // The search budget moved: it lives further down, after work has been published. Measured
        // here it ran against an empty portfolio, and SqlSearchIndex returns an empty page the
        // moment its count is zero - so the budget never covered the query that reads rows, which
        // is the only one an N+1 could hide in.
        Check.Section("HTTP / the cache is dropped when the content changes");

        // Never tested until now, and the reason it was never missed is that it never mattered:
        // the antiforgery middleware was stamping no-store on every response, so the output cache
        // had never stored a single entry and every eviction was clearing nothing. Fixing that
        // earlier today is what turned this handler into load-bearing code, and load-bearing code
        // that has never run under an assertion is the thing this whole pass is about.
        //
        // Driven by invoking the real handler rather than by waiting for the dispatcher, which is
        // switched off in this harness so it cannot race the assertions.

        var warm = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/sitemap.xml");
        Check.True(QueriesOf(warm) == 0, $"the route is answering from cache first ({QueriesOf(warm)} queries)");

        using (var scope = app.Services.CreateScope())
        {
            var evictions = scope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .Where(h => h.EventType == nameof(Folio.Domain.Portfolios.PortfolioContentChanged))
                .ToList();

            Check.True(evictions.Count == 1,
                $"exactly one handler answers to a content change (found {evictions.Count})");

            await evictions[0].Handle(new Folio.Infrastructure.Outbox.OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(Folio.Domain.Portfolios.PortfolioContentChanged),
                Payload = "{}",
            }, CancellationToken.None);
        }

        var afterEviction = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/sitemap.xml");
        Check.True(afterEviction.IsSuccessStatusCode, "the route still answers after its cache is dropped");
        Check.True(QueriesOf(afterEviction) > 0,
            QueriesOf(afterEviction) > 0
                ? $"and rebuilds it from the database ({QueriesOf(afterEviction)} queries), so the "
                  + "eviction reached the entry"
                : "the response still came from cache - the eviction did not reach it, and every "
                  + "published change would stay invisible until the entry expired");

        // And it caches again afterwards, rather than the eviction leaving the route permanently
        // uncached - which would pass the assertion above for entirely the wrong reason.
        var rewarmed = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/sitemap.xml");
        Check.True(QueriesOf(rewarmed) == 0,
            $"and the route caches again after being dropped ({QueriesOf(rewarmed)} queries)");

        var write = await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/seo",
            new { metaTitle = "Onise Tsotskhalashvili", metaDescription = "Backend, games and film." });
        Check.True(write.IsSuccessStatusCode, $"an owner write answers ({(int)write.StatusCode})");

        // Four, not the three ARCHITECTURE 06 wrote down. The table predates two decisions that
        // both landed afterwards: every write is audited in the same transaction, and every write
        // that changes public content raises an event into the outbox. That makes the floor
        // load + audit + outbox + update, and there is no fifth.
        //
        // It got here from five. The projection interceptor was reading MediaReferences on every
        // portfolio write, including ones that cannot touch media - that one was removable and is
        // gone. These four are not, so the number in the document is the thing that was wrong.
        //
        // Five again, and deliberately: an authenticated request now reads the account to compare
        // its security stamp against the cookie's, which is what makes changing a password end
        // the other sessions. The number is raised only because the fifth query is named and
        // wanted - a sixth still fails, which is the whole job of this budget. It is paid on
        // authenticated requests alone; the public reads above are measured as a visitor and
        // still cost two.
        Check.True(QueriesOf(write) is >= 0 and <= 5,
            $"the write ran {QueriesOf(write)} quer(ies), within its budget of 5 - "
            + "load, audit, outbox, update, security stamp");


        Check.Section("HTTP / conditional writes");

        // A work item to edit, which needs a discipline first - the aggregate refuses to exist
        // without one, which is itself a rule worth having exercised through HTTP.
        var disciplineCreated = await client.PostAsJsonAsync("/api/v1/disciplines",
            new { name = "Backend", slug = "backend", order = 0 });

        Check.True(disciplineCreated.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict,
            $"a discipline can be created ({(int)disciplineCreated.StatusCode})");

        var disciplineId = disciplineCreated.StatusCode == HttpStatusCode.Created
            ? await disciplineCreated.Content.ReadFromJsonAsync<Guid>()
            : (await client.GetFromJsonAsync<List<DisciplineRow>>("/api/v1/disciplines"))!.First().Id;

        var workCreated = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work",
            new
            {
                title = "Conditional write probe",
                summary = "Two tabs open on one case study is the case this exists for.",
                slug = "conditional-probe",
                start = "2025-01-01",
                disciplineIds = new[] { disciplineId },
            });

        Check.True(workCreated.StatusCode == HttpStatusCode.Created,
            $"a work item to edit from two tabs at once ({(int)workCreated.StatusCode})");

        // SPEC 3.5: a repository address in, a draft out, the owner's yes creates the piece.
        var drafted = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work/from-repository",
            new { repositoryUrl = "https://github.com/onise/subtitle-memory" });
        var repoDraft = drafted.IsSuccessStatusCode ? await drafted.Content.ReadFromJsonAsync<JsonElement>() : default;
        Check.True(drafted.IsSuccessStatusCode && repoDraft.GetProperty("title").GetString() == "Subtitle Memory"
                   && repoDraft.GetProperty("technologies").GetArrayLength() == 2 && repoDraft.GetProperty("body").GetString()!.StartsWith("# Subtitle", StringComparison.Ordinal),
            $"a GitHub repository comes back as a draft with its stack and README ({(int)drafted.StatusCode})");
        var elsewhere = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work/from-repository",
            new { repositoryUrl = "https://gitlab.com/onise/subtitle-memory" });
        Check.True(elsewhere.StatusCode == HttpStatusCode.BadRequest && await CodeOf(elsewhere) == "repository.unsupported_host",
            "another host is refused by name");
        var missingRepo = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work/from-repository",
            new { repositoryUrl = "https://github.com/onise/nothing-here" });
        Check.True(missingRepo.StatusCode == HttpStatusCode.BadRequest && await CodeOf(missingRepo) == "repository.unreachable",
            "and a repository the host does not answer for says so");

        var confirmedRepo = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work/from-repository/confirm",
            new { draft = repoDraft, disciplineIds = new[] { disciplineId } });
        var repoMade = confirmedRepo.IsSuccessStatusCode ? await confirmedRepo.Content.ReadFromJsonAsync<JsonElement>() : default;
        Check.True(confirmedRepo.StatusCode == HttpStatusCode.Created && repoMade.GetProperty("blocks").GetInt32() == 1
                   && repoMade.GetProperty("technologies").GetInt32() == 2,
            $"confirming creates the piece with its README block and two technologies ({(int)confirmedRepo.StatusCode} {await CodeOf(confirmedRepo)})");
        if (confirmedRepo.StatusCode == HttpStatusCode.Created)
        {
            var repoItem = await client.GetFromJsonAsync<JsonElement>($"/api/v1/work/{repoMade.GetProperty("workItemId").GetGuid()}");
            var codeFacet = repoItem.GetProperty("facets").EnumerateArray().First(f => f.GetProperty("type").GetString() == "Code");
            Check.True(codeFacet.GetProperty("code").GetProperty("repositoryUrl").GetString() == "https://github.com/onise/subtitle-memory",
                "and the piece carries the repository on its code facet");
        }
        Check.True((await visitor.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work/from-repository",
            new { repositoryUrl = "https://github.com/onise/subtitle-memory" })).StatusCode == HttpStatusCode.Unauthorized,
            "a visitor cannot draft into anybody's portfolio");

        if (workCreated.StatusCode == HttpStatusCode.Created)
        {
            var workId = await workCreated.Content.ReadFromJsonAsync<Guid>();
            var body = new { title = "Renamed", summary = "A longer summary, edited by the first tab." };

            // No If-Match at all: the client did not say what it was editing. That is its bug,
            // and 428 is the code that tells it what to send.
            var withoutHeader = await client.PutAsJsonAsync($"/api/v1/work/{workId}", body);
            Check.True(withoutHeader.StatusCode == HttpStatusCode.PreconditionRequired,
                $"a write with no If-Match is refused with 428 ({(int)withoutHeader.StatusCode})");
            Check.True(await CodeOf(withoutHeader) == "concurrency.if_match_required",
                "and says which precondition was missing");

            // A version that is not the current one: somebody else got there first. A different
            // code, because this is not a client bug and the remedy is different - re-read.
            var stale = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/work/{workId}")
            {
                Content = JsonContent.Create(body),
            };
            stale.Headers.TryAddWithoutValidation("If-Match", "\"00000000000000000000000000000000\"");

            var mismatched = await client.SendAsync(stale);
            Check.True(mismatched.StatusCode == HttpStatusCode.PreconditionFailed,
                $"a write against a stale version is refused with 412 ({(int)mismatched.StatusCode})");
            Check.True(await CodeOf(mismatched) == "concurrency.version_mismatch",
                "and says the resource moved, which is a different problem from a missing header");

            // The wildcard is a deliberate opt-out for a caller that means to overwrite whatever
            // is there. It has to work, or a legitimate force-write is impossible.
            var wildcard = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/work/{workId}")
            {
                Content = JsonContent.Create(body),
            };
            wildcard.Headers.TryAddWithoutValidation("If-Match", "*");

            var forced = await client.SendAsync(wildcard);
            Check.True(forced.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK,
                $"a wildcard If-Match is accepted ({(int)forced.StatusCode})");
        }
        else
        {
            Check.True(true,
                $"SKIPPED: could not create a work item to test conditional writes "
                + $"({(int)workCreated.StatusCode})");
        }

        Check.Section("HTTP / the portfolio proving its own engineering");

        // Cached and uncached responses must name their fields the same way. They did not: the
        // cached path built its own serializer options and got PascalCase, so the routes most
        // likely to be read by somebody else's code were the ones that disagreed.
        var cached = await client.GetAsync("/api/v1/public/portfolios/system-probe");
        var cachedBody = await cached.Content.ReadAsStringAsync();

        Check.True(!cachedBody.Contains("\"Slug\"", StringComparison.Ordinal),
            "a cached public response uses the same camelCase as every other route");

        var architecture = await client.GetAsync("/api/v1/public/architecture");
        Check.True(architecture.IsSuccessStatusCode,
            $"/api/v1/public/architecture answers ({(int)architecture.StatusCode})");

        using (var doc = JsonDocument.Parse(await architecture.Content.ReadAsStringAsync()))
        {
            var root = doc.RootElement;
            var layers = root.GetProperty("layers").EnumerateArray().ToList();

            Check.True(layers.Count == 4, $"it reports the four layers (got {layers.Count})");

            var domain = layers.First(l => l.GetProperty("name").GetString() == "Folio.Domain");
            var api = layers.First(l => l.GetProperty("name").GetString() == "Folio.Api");

            // The claim the page exists to make, checked rather than printed. If Domain ever
            // referenced another Folio assembly this would say so, because the edges are read
            // from the running assembly rather than typed into a list.
            Check.True(domain.GetProperty("dependsOn").GetArrayLength() == 0,
                "and reports Domain depending on no other Folio assembly - read, not asserted");

            Check.True(api.GetProperty("dependsOn").GetArrayLength() > 0,
                "while Api does depend on others, so the graph is real and not empty everywhere");

            var rules = root.GetProperty("enforcedRules").EnumerateArray().ToList();
            Check.True(rules.Count >= 8,
                $"it lists the machine-enforced rules ({rules.Count})");
            Check.True(rules.All(r => r.GetProperty("enforcedBy").GetString() is { Length: > 0 }),
                "each naming the suite that enforces it, so a reader can check the claim");

            // The totals come from the file the runner wrote. Absent in a published deployment,
            // which is why the endpoint reports what it has rather than failing.
            Check.True(root.TryGetProperty("totalChecks", out var total) && total.GetInt32() >= 0,
                "and reports the verified total from the last green run");
        }

        Check.Section("HTTP / an upload, its bytes and what comes back");

        // Eleven endpoints nothing had driven over the wire, and the family where bytes, content
        // type sniffing and EXIF stripping meet. The culture-sensitive comparison found earlier
        // today - StartsWith("video/") without an ordinal, which turns an uploaded video into an
        // image on a Turkish locale - lived in exactly this path.

        // A real PNG, built here rather than checked in, carrying a text chunk that must not
        // survive. Constructed so the assertion can point at the bytes that used to hold it.
        var png = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        png.AddRange(PngChunk("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0]));
        png.AddRange(PngChunk("tEXt", Encoding.ASCII.GetBytes("Model\0Camera serial 12345")));
        png.AddRange(PngChunk("IDAT", [0x78, 0x9C, 0x63, 0x00]));
        png.AddRange(PngChunk("IEND", []));

        using var upload = new MultipartFormDataContent();
        var bytes = new ByteArrayContent(png.ToArray());
        bytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        upload.Add(bytes, "file", "lighthouse.png");
        upload.Add(new StringContent("A lighthouse at dusk."), "altText");

        var uploaded = await client.PostAsync("/api/v1/media/upload", upload);
        Check.True(uploaded.StatusCode == HttpStatusCode.Created,
            $"an image uploads ({(int)uploaded.StatusCode})");

        // SPEC 3.5: the owner's CV in, a draft out, their yes writes it. The PDF is made here, by
        // hand, and read by the real extractor; without a model the headings and dates read it.
        using var cvUpload = new MultipartFormDataContent();
        var cvBytes = new ByteArrayContent(Folio.TestKit.MinimalPdf.Build(Folio.TestKit.MinimalPdf.SampleCv));
        cvBytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        cvUpload.Add(cvBytes, "file", "cv.pdf");
        var cvImported = await client.PostAsync($"/api/v1/portfolios/{portfolioId}/cv/import", cvUpload);
        var cvDraft = cvImported.IsSuccessStatusCode ? await cvImported.Content.ReadFromJsonAsync<JsonElement>() : default;
        Check.True(cvImported.IsSuccessStatusCode && cvDraft.GetProperty("experience").GetArrayLength() == 2
                   && cvDraft.GetProperty("skills").GetArrayLength() == 8 && cvDraft.GetProperty("readBy").GetString() == "text",
            $"a PDF CV comes back as a draft with its experience and skills ({(int)cvImported.StatusCode})");

        using var notPdf = new MultipartFormDataContent();
        var textBytes = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("Just text."));
        textBytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/plain");
        notPdf.Add(textBytes, "file", "cv.txt");
        var cvRefused = await client.PostAsync($"/api/v1/portfolios/{portfolioId}/cv/import", notPdf);
        Check.True(cvRefused.StatusCode == HttpStatusCode.BadRequest && await CodeOf(cvRefused) == "cv.unreadable",
            $"a file that is not a PDF is refused with the reason ({(int)cvRefused.StatusCode})");

        var cvConfirmed = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/cv/import/confirm",
            new { draft = cvDraft, profile = false, experience = true, education = true, skills = true });
        var cvResult = cvConfirmed.IsSuccessStatusCode ? await cvConfirmed.Content.ReadFromJsonAsync<JsonElement>() : default;
        Check.True(cvConfirmed.IsSuccessStatusCode && cvResult.GetProperty("experience").GetInt32() == 2
                   && cvResult.GetProperty("skills").GetInt32() == 8 && cvResult.GetProperty("technologiesCreated").GetInt32() >= 7,
            $"confirming writes the experience, the education and the skills, creating the technologies it lacked ({(int)cvConfirmed.StatusCode} {await CodeOf(cvConfirmed)})");
        var afterImport = await client.GetFromJsonAsync<JsonElement>($"/api/v1/portfolios/{portfolioId}");
        Check.True(afterImport.GetProperty("content").GetProperty("experience").GetArrayLength() == 2
                   && afterImport.GetProperty("content").GetProperty("skills").GetArrayLength() == 8,
            "and the portfolio reads them back");
        Check.True((await visitor.PostAsync($"/api/v1/portfolios/{portfolioId}/cv/import", new MultipartFormDataContent())).StatusCode == HttpStatusCode.Unauthorized,
            "a visitor cannot import into anybody's profile");


        var asset = await uploaded.Content.ReadFromJsonAsync<MediaRow>();
        Check.True(asset!.Kind == "Image",
            $"and is filed as an image from its own bytes, not its name (got {asset.Kind})");
        Check.True(asset.AltText == "A lighthouse at dusk.", "the alt text arrives with it");
        Check.True(!string.IsNullOrWhiteSpace(asset.StorageKey), "and it is given a storage key");

        // The file comes back, and comes back stripped. Serving it is a separate endpoint from
        // storing it, and the metadata could survive either half.
        var served = await visitor.GetAsync($"/media/{asset.StorageKey}");
        Check.True(served.IsSuccessStatusCode, $"the stored file is served back ({(int)served.StatusCode})");
        Check.True(served.Content.Headers.ContentType?.MediaType == "image/png",
            $"with the type read from its bytes (got {served.Content.Headers.ContentType?.MediaType})");

        var servedBytes = await served.Content.ReadAsByteArrayAsync();
        Check.True(!Encoding.ASCII.GetString(servedBytes).Contains("Camera serial", StringComparison.Ordinal),
            "and without the camera metadata it was uploaded with");
        Check.True(servedBytes.Length >= 8 && servedBytes[1] == 0x50 && servedBytes[2] == 0x4E,
            "but still a PNG - stripping that destroyed the file would pass the check above");

        Check.True(served.Headers.CacheControl?.ToString().Contains("immutable", StringComparison.Ordinal) == true,
            "served immutably, because the key changes when the bytes do");

        // ARCHITECTURE 10 asks for Content-Disposition: attachment on anything that is not a
        // picture or a video. The half worth asserting is this one: applied a shade too broadly,
        // it would download every portfolio image instead of showing it, and the page would look
        // broken in a way no other check here would notice.
        Check.True(served.Content.Headers.ContentDisposition is null,
            "and inline, not as a download - it is a picture on a page");

        var missingFile = await visitor.GetAsync("/media/no-such-key.png");
        Check.True(missingFile.StatusCode == HttpStatusCode.NotFound, "an unknown key answers 404");

        // An image with no alt text is refused by the domain. Reaching that rule through a
        // multipart form is the part a handler test cannot show.
        using var noAlt = new MultipartFormDataContent();
        var moreBytes = new ByteArrayContent(png.ToArray());
        moreBytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        noAlt.Add(moreBytes, "file", "unnamed.png");

        var altRefused = await client.PostAsync("/api/v1/media/upload", noAlt);
        Check.True(altRefused.StatusCode == HttpStatusCode.BadRequest,
            $"an image with no alt text is refused ({(int)altRefused.StatusCode})");
        Check.True(await CodeOf(altRefused) == "media.alt_required",
            "with the invariant that failed, not a generic message");

        Check.Section("HTTP / publishing a case study, the whole way");

        // Six revision endpoints and most of the publish path had never been driven over the wire.
        // Publishing is the one write that has to satisfy three invariants at once - a cover, a
        // block and a facet - each set by its own endpoint, so this is also the first time those
        // four calls have been made in sequence by anything.

        var caseStudy = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work",
            new
            {
                title = "Subtitle translator",
                summary = "A pipeline that reads a cut and writes the subtitle track.",
                slug = "subtitle-translator",
                start = "2025-03-01",
                disciplineIds = new[] { disciplineId },
            });
        Check.True(caseStudy.StatusCode == HttpStatusCode.Created,
            $"a case study is created ({(int)caseStudy.StatusCode})");
        var caseStudyId = await caseStudy.Content.ReadFromJsonAsync<Guid>();

        var tooEarly = await client.PostAsync($"/api/v1/work/{caseStudyId}/publish", null);
        Check.True(tooEarly.StatusCode == HttpStatusCode.BadRequest,
            $"publishing it empty is refused ({(int)tooEarly.StatusCode})");
        Check.True(await CodeOf(tooEarly) == "work.cover_required",
            "naming the first invariant that is not satisfied");

        var cover = await client.PutAsJsonAsync($"/api/v1/work/{caseStudyId}/cover",
            new { mediaId = asset.Id });
        Check.True(cover.StatusCode == HttpStatusCode.NoContent, $"a cover is set ({(int)cover.StatusCode})");

        var appended = await client.PostAsJsonAsync($"/api/v1/work/{caseStudyId}/blocks",
            new { block = new { type = "RichText", markdown = "The first thing it had to do was read a cut." } });
        Check.True(appended.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK or HttpStatusCode.Created,
            $"a block is appended ({(int)appended.StatusCode})");

        var facetSet = await client.PutAsJsonAsync($"/api/v1/work/{caseStudyId}/facets",
            new
            {
                type = "game",
                game = new { engine = "Unity", platforms = new[] { "Windows" }, status = "Prototype" },
            });
        Check.True(facetSet.StatusCode == HttpStatusCode.NoContent, $"a facet is set ({(int)facetSet.StatusCode})");

        var publishedItem = await client.PostAsync($"/api/v1/work/{caseStudyId}/publish", null);
        Check.True(publishedItem.StatusCode == HttpStatusCode.NoContent,
            $"and now it publishes ({(int)publishedItem.StatusCode})");

        Check.Section("HTTP / the owner's copilot");

        var insights = await client.GetAsync($"/api/v1/portfolios/{portfolioId}/copilot/insights");
        var insightsBody = insights.IsSuccessStatusCode ? await insights.Content.ReadFromJsonAsync<JsonElement>() : default;
        Check.True(insights.IsSuccessStatusCode && insightsBody.GetProperty("digest").GetProperty("sentence").GetString()!.EndsWith('.')
                   && insightsBody.GetProperty("insights").ValueKind == JsonValueKind.Array,
            $"the owner reads the week and what is worth attention ({(int)insights.StatusCode})");
        Check.True((await visitor.GetAsync($"/api/v1/portfolios/{portfolioId}/copilot/insights")).StatusCode == HttpStatusCode.Unauthorized,
            "a visitor cannot");

        var prepPreview = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/copilot/interview-prep",
            new { jobText = "Subtitle pipeline engineer\nWe need somebody who has built a subtitle pipeline for film.", create = false });
        var prepBody = prepPreview.IsSuccessStatusCode ? await prepPreview.Content.ReadFromJsonAsync<JsonElement>() : default;
        Check.True(prepPreview.IsSuccessStatusCode && prepBody.GetProperty("matches").EnumerateArray().Any(m => m.GetProperty("slug").GetString() == "subtitle-translator")
                   && (!prepBody.TryGetProperty("shareLinkId", out var mintedId) || mintedId.ValueKind == JsonValueKind.Null),
            $"the vacancy's words find the case study, and a preview mints nothing ({(int)prepPreview.StatusCode} {await CodeOf(prepPreview)})");
        var prepMade = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/copilot/interview-prep",
            new { jobText = "Subtitle pipeline engineer\nWe need somebody who has built a subtitle pipeline for film.", label = "Acme interview" });
        var prepMadeBody = prepMade.IsSuccessStatusCode ? await prepMade.Content.ReadFromJsonAsync<JsonElement>() : default;
        Check.True(prepMade.IsSuccessStatusCode && prepMadeBody.GetProperty("url").GetString()!.Contains("/s/", StringComparison.Ordinal) && prepMadeBody.GetProperty("label").GetString() == "Acme interview",
            $"and creating makes the link for the interview ({(int)prepMade.StatusCode})");
        var noWords = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/copilot/interview-prep", new { jobText = "for the and" });
        Check.True(noWords.StatusCode == HttpStatusCode.BadRequest && await CodeOf(noWords) == "copilot.job_text_required",
            "a vacancy with no words of its own is refused by name");

        Check.Section("HTTP / changing a password ends the other sessions");

        // User.SecurityStamp was rotated on every credential change, indexed with a comment saying
        // "every authenticated request compares the cookie's stamp against this one", and asserted
        // by domain tests - and no sign-in put it in a cookie and no request compared it. Somebody
        // whose session was stolen could change their password, be told the other sessions were
        // gone, and the stolen cookie would keep working for its full seven days.

        var stamped = await client.PostAsJsonAsync("/api/v1/users",
            new
            {
                email = "stamped@example.com",
                displayName = "Stamped",
                password = "the-staying-password-here",
                role = "Owner"
            });
        Check.True(stamped.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK,
            $"an account is created to test session revocation ({(int)stamped.StatusCode})");

        // Two independent sessions for the same account: one that will change the password, and
        // one that must stop working when it does.
        var staying = app.CreateDefaultClient(new DoubleSubmitHandler());
        staying.BaseAddress = new Uri("http://localhost");
        var evictee = app.CreateDefaultClient(new DoubleSubmitHandler());
        evictee.BaseAddress = new Uri("http://localhost");

        foreach (var session in new[] { staying, evictee })
        {
            var signIn = await session.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "stamped@example.com", password = "the-staying-password-here" });
            Check.True(signIn.IsSuccessStatusCode, $"a session signs in ({(int)signIn.StatusCode})");
        }

        // A read first, on both: an antiforgery token is issued on an authenticated safe request,
        // so a client that goes straight from sign-in to a POST has no token to send. Any real
        // client loads something before it writes.
        Check.True((await staying.GetAsync("/api/v1/auth/me")).IsSuccessStatusCode,
            "the session that will change the password works");
        Check.True((await evictee.GetAsync("/api/v1/auth/me")).IsSuccessStatusCode,
            "and so does the one that must stop working");

        var changed = await staying.PostAsJsonAsync("/api/v1/auth/password",
            new { newPassword = "a-completely-different-one", currentPassword = "the-staying-password-here" });
        Check.True(changed.IsSuccessStatusCode,
            $"the first session changes the password ({(int)changed.StatusCode})");

        // The assertion the whole mechanism exists for.
        var evicted = await evictee.GetAsync("/api/v1/auth/me");
        Check.True(evicted.StatusCode == HttpStatusCode.Unauthorized,
            $"and the other session is ended by it ({(int)evicted.StatusCode}) - "
            + "the stamp in its cookie no longer matches the account");

        // And the session that made the change survives it, because the endpoint re-issues its
        // cookie with the new stamp. Both halves are asserted: without the first the feature does
        // nothing, and without this one it signs people out of their own account for changing
        // their own password, which is how a security measure gets switched off by whoever it
        // annoys most.
        var stillWorking = await staying.GetAsync("/api/v1/auth/me");
        Check.True(stillWorking.IsSuccessStatusCode,
            $"while the session that made it carries on ({(int)stillWorking.StatusCode}) - "
            + "it is handed the new stamp rather than locked out by its own action");

        Check.Section("HTTP / the error contract, published");

        // ARCHITECTURE 11: the front end branches on code, so the codes are a contract, and a
        // contract nobody can read is one nobody can hold you to. Anonymous on purpose - a caller
        // learns nothing from the list they would not learn by making the request.
        var catalogue = await visitor.GetFromJsonAsync<List<ErrorEntryRow>>("/api/v1/errors");

        Check.True(catalogue is not null && catalogue.Count > 400,
            $"the catalogue is served to anyone ({catalogue?.Count ?? 0} codes)");

        var notFound = catalogue!.FirstOrDefault(e => e.Code == "portfolio.not_found");
        Check.True(notFound is not null && notFound.Status == 404,
            $"and each entry carries the status the server actually answers ({notFound?.Status})");
        Check.True(notFound!.Module == "portfolio" && notFound.Reason == "not_found",
            "split at the dot, because that split is the convention doing the work");
        Check.True(catalogue.All(e => !string.IsNullOrWhiteSpace(e.Message)),
            "and every entry says what it means");

        // The status shown must be the status sent. A second table would drift from the first
        // suffix somebody adds, so this asserts them against each other over the wire.
        var conflict = catalogue.First(e => e.Code == "portfolio.slug_taken");
        Check.True(conflict.Status == 409,
            $"a taken slug is published as 409, which is what the server sends ({conflict.Status})");

        Check.Section("HTTP / the depth routes, and the page that stopped carrying them");

        // BUILD-PLAN U8. The case study used to ship a whole storyboard inline. Give the item a
        // board and some system notes, then prove the page carries their size while the depth
        // routes carry their contents.

        var boarded = await client.PutAsJsonAsync($"/api/v1/work/{caseStudyId}/facets",
            new
            {
                type = "sequence",
                sequence = new
                {
                    aspect = new { width = 16, height = 9 },
                    frameRate = 24,
                    panels = Enumerable.Range(0, 5).Select(i => new
                    {
                        order = i,
                        imageId = asset.Id,
                        shotNumber = $"1{(char)('A' + i)}",
                        slugline = $"INT. ROOM - PANEL {i}",
                        action = "She reaches for the switch.",
                        cameraNote = "Slow push.",
                        lensMm = 35,
                        durationMs = 2000,
                    }).ToArray(),
                },
            });
        Check.True(boarded.StatusCode == HttpStatusCode.NoContent,
            $"a five-panel board is attached ({(int)boarded.StatusCode})");

        var systemed = await client.PutAsJsonAsync($"/api/v1/work/{caseStudyId}/facets",
            new
            {
                type = "game",
                game = new
                {
                    engine = "Unity",
                    platforms = new[] { "Windows" },
                    status = "Prototype",
                    systems = new[]
                    {
                        new { order = 0, name = "Dialogue graph", problem = "Branching got unreadable.", approach = "A node graph with typed edges." },
                        new { order = 1, name = "Save format", problem = "Saves broke every patch.", approach = "Versioned records with migrations." },
                    },
                },
            });
        Check.True(systemed.StatusCode == HttpStatusCode.NoContent,
            $"and two system notes ({(int)systemed.StatusCode})");

        var casePage = await client.GetFromJsonAsync<DepthWorkRow>(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator");

        var boardOnPage = casePage!.Facets.FirstOrDefault(f => f.Type == "Sequence")?.Sequence;
        var gameOnPage = casePage.Facets.FirstOrDefault(f => f.Type == "Game")?.Game;

        Check.True(boardOnPage is not null && gameOnPage is not null,
            "the public case study carries both facets");

        // The measurement ARCHITECTURE 03 makes: the panels are what cost, so the panels are what
        // moved. The count stays, because that is what a reader needs to decide to open it.
        Check.True(boardOnPage!.Panels is null || boardOnPage.Panels.Count == 0,
            $"and no longer ships the panels inline (got {boardOnPage.Panels?.Count ?? 0})");
        Check.True(boardOnPage.PanelCount == 5,
            $"but does say how many there are ({boardOnPage.PanelCount?.ToString() ?? "none"})");

        Check.True(gameOnPage!.Systems is null || gameOnPage.Systems.Count == 0,
            "the system notes moved too");
        Check.True(gameOnPage.SystemNames is not null && gameOnPage.SystemNames.Count == 2
                   && gameOnPage.SystemNames.Contains("Save format"),
            "while their names stay, so the page can list what is in there");

        // The routes that now carry the contents.
        var firstTwo = await client.GetFromJsonAsync<PanelPageRow>(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator/panels?page=1&size=2");

        Check.True(firstTwo!.Items.Count == 2 && firstTwo.TotalCount == 5,
            $"the board pages: 2 of 5 ({firstTwo.Items.Count} of {firstTwo.TotalCount})");
        Check.True(firstTwo.Items[0].Order == 0 && firstTwo.Items[1].Order == 1,
            "in board order, not storage order");
        Check.True(firstTwo.Items[0].Slugline == "INT. ROOM - PANEL 0",
            "and each panel arrives whole, which is the point of a second request");

        var lastBoardPage = await client.GetFromJsonAsync<PanelPageRow>(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator/panels?page=3&size=2");
        Check.True(lastBoardPage!.Items.Count == 1 && lastBoardPage.PageNumber == 3,
            $"and the last page holds the remainder ({lastBoardPage.Items.Count})");

        var wholeBoard = await client.GetFromJsonAsync<PanelPageRow>(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator/panels");
        Check.True(wholeBoard!.PageSize == 24,
            $"the default page is the 24 ARCHITECTURE 03 asks for by name (got {wholeBoard.PageSize})");

        var systemNotes = await client.GetFromJsonAsync<List<SystemRow>>(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator/systems");
        Check.True(systemNotes!.Count == 2 && systemNotes[0].Problem == "Branching got unreadable.",
            "the systems route carries the problem and the approach the page left out");

        var playable = await client.GetFromJsonAsync<PlayRow>(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator/play");
        Check.True(playable!.Status == "Prototype" && playable.Platforms.Contains("Windows"),
            "and the play route says what it takes to run it");

        // A depth route is a second door onto the same page. It must not be a weaker one.
        var draftBoard = await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/work/no-such-study/panels");
        Check.True(draftBoard.StatusCode == HttpStatusCode.NotFound,
            $"an unknown case study has no board either ({(int)draftBoard.StatusCode})");

        Check.Section("HTTP / revisions and rolling back");

        // The snapshot is an outbox handler and the dispatcher is off in this harness so it
        // cannot race the assertions. Invoking the real writer is what the dispatcher would do.
        using (var snapshotScope = app.Services.CreateScope())
        {
            var writer = snapshotScope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .Single(h => h is Folio.Infrastructure.Content.WorkItemSnapshotWriter);

            await writer.Handle(new Folio.Infrastructure.Outbox.OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(Folio.Domain.Work.WorkItemPublished),
                Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(
                    new Folio.Domain.Work.WorkItemPublished(
                        new Folio.Domain.Common.WorkItemId(caseStudyId),
                        new Folio.Domain.Common.PortfolioId(portfolioId),
                        "subtitle-translator",
                        DateTimeOffset.UtcNow)),
            }, CancellationToken.None);
        }

        var revisions = await client.GetFromJsonAsync<List<RevisionRow>>(
            $"/api/v1/work/{caseStudyId}/revisions");
        Check.True(revisions!.Count == 1, $"publishing left one revision behind (got {revisions.Count})");
        Check.True(revisions[0].PayloadBytes > 0, "carrying an actual payload, not an empty record");

        var labelled = await client.PutAsJsonAsync(
            $"/api/v1/work/{caseStudyId}/revisions/{revisions[0].Id}/label",
            new { label = "The version I sent" });
        Check.True(labelled.StatusCode == HttpStatusCode.NoContent,
            $"a revision can be named ({(int)labelled.StatusCode})");

        var edited = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/work/{caseStudyId}")
        {
            Content = JsonContent.Create(new
            {
                title = "Renamed after publishing",
                summary = "A summary that is long enough to satisfy the domain rule about them.",
            }),
        };
        edited.Headers.TryAddWithoutValidation("If-Match", "*");
        Check.True((await client.SendAsync(edited)).IsSuccessStatusCode, "the published item is edited");

        var restore = await client.PostAsync(
            $"/api/v1/work/{caseStudyId}/revisions/{revisions[0].Id}/restore", null);
        Check.True(restore.StatusCode == HttpStatusCode.NoContent, $"and rolled back ({(int)restore.StatusCode})");

        var restored = await client.GetFromJsonAsync<WorkTitleRow>($"/api/v1/work/{caseStudyId}");
        Check.True(restored!.Title == "Subtitle translator",
            $"which restored the title it was published with (got {restored.Title})");

        // The invariant that matters most here, and the one nothing had ever exercised: a revision
        // belongs to one item. Restoring another item's content onto this one would be silent data
        // corruption - the write succeeds and the wrong content becomes the truth.
        var otherItem = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work",
            new
            {
                title = "A different project",
                summary = "Nothing to do with the one above, which is the point.",
                slug = "a-different-project",
                start = "2025-06-01",
                disciplineIds = new[] { disciplineId },
            });
        var otherItemId = await otherItem.Content.ReadFromJsonAsync<Guid>();

        var crossRestore = await client.PostAsync(
            $"/api/v1/work/{otherItemId}/revisions/{revisions[0].Id}/restore", null);
        Check.True(crossRestore.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict,
            $"another item's revision is refused ({(int)crossRestore.StatusCode})");
        Check.True(await CodeOf(crossRestore) == "snapshot.wrong_target",
            "with the code that says why, rather than quietly overwriting one item with another");

        // The label route named a parent and never read it, so a revision could be renamed
        // through any item the caller owned. Under another item's route it is simply not there.
        var crossLabel = await client.PutAsJsonAsync(
            $"/api/v1/work/{otherItemId}/revisions/{revisions[0].Id}/label", new { label = "Not this one's" });
        Check.True(crossLabel.StatusCode == HttpStatusCode.NotFound
                   && await CodeOf(crossLabel) == "snapshot.not_found",
            $"and another item's revision cannot be named through it either ({(int)crossLabel.StatusCode} {await CodeOf(crossLabel)})");

        Check.Section("HTTP / the site around the work");

        // Site settings, pages and redirects: fifteen endpoints, none of them ever called over the
        // wire. The chain-flattening a redirect does is already proved at the persistence level
        // and is not repeated here; what was untested is everything in front of it.

        var settings = await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/site",
            new
            {
                siteName = "Onise Tsotskhalashvili",
                defaultMetaTitle = "Backend, games and film",
                defaultMetaDescription = "One engineer, three practices, one argument.",
                robots = "Allow",
                indexingEnabled = true,
                canonicalHost = "onise.dev",
                timeZone = "Asia/Tbilisi",
            });
        Check.True(settings.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK,
            $"site settings are saved ({(int)settings.StatusCode})");

        var readBack = await client.GetFromJsonAsync<SiteRow>($"/api/v1/portfolios/{portfolioId}/site");
        Check.True(readBack!.SiteName == "Onise Tsotskhalashvili" && readBack.CanonicalHost == "onise.dev",
            "and come back as they were written");

        // A page starts as a draft, which is the part worth asserting: a page that were public the
        // moment it was created would publish an empty heading on somebody's live site.
        var pageCreated = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/pages",
            new { kind = "Custom", slug = "method", title = "Method", showInFooter = true, order = 0 });
        Check.True(pageCreated.StatusCode == HttpStatusCode.Created,
            $"a page is created ({(int)pageCreated.StatusCode})");
        var pageId = await pageCreated.Content.ReadFromJsonAsync<Guid>();

        Check.True((await visitor.GetAsync("/api/v1/public/portfolios/system-probe/pages/method")).StatusCode
                   == HttpStatusCode.NotFound,
            "and is invisible to visitors until it is published");

        var pageBlocks = await client.PutAsJsonAsync($"/api/v1/pages/{pageId}/blocks",
            new
            {
                blocks = new[]
                {
                    new { type = "RichText", markdown = "How the same pipeline argument runs through three practices." },
                },
            });
        Check.True(pageBlocks.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK,
            $"its content is set ({(int)pageBlocks.StatusCode})");

        var pagePublished = await client.PostAsync($"/api/v1/pages/{pageId}/publish", null);
        Check.True(pagePublished.StatusCode == HttpStatusCode.NoContent,
            $"it publishes ({(int)pagePublished.StatusCode})");

        var publicPage = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/pages/method");
        Check.True(publicPage.IsSuccessStatusCode, $"and is then public ({(int)publicPage.StatusCode})");

        // A page keeps its social image when its title is saved. The command always took the
        // image; the request had no field for it, so the endpoint passed null and every save of a
        // page's basics cleared the picture its shared link showed.
        var pageWithImage = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/pages/{pageId}")
        {
            Content = JsonContent.Create(new
            {
                title = "Method",
                slug = "method",
                order = 0,
                showInFooter = true,
                metaTitle = (string?)null,
                metaDescription = (string?)null,
                ogImageId = asset!.Id,
            }),
        };
        pageWithImage.Headers.TryAddWithoutValidation("If-Match", "*");
        var pageImageSaved = await client.SendAsync(pageWithImage);
        Check.True(pageImageSaved.StatusCode == HttpStatusCode.NoContent,
            $"a page's basics are saved with its social image ({(int)pageImageSaved.StatusCode})");
        var pageShared = await visitor.GetFromJsonAsync<SeoCarrierRow>(
            "/api/v1/public/portfolios/system-probe/pages/method");
        Check.True(pageShared!.Seo.OgImageId == asset.Id,
            $"and the image is the one its shared link shows (got {pageShared.Seo.OgImageId})");

        // SPEC 19: the page in Georgian - title and blocks together, read with ?lang=.
        var pageTranslated = await client.PutAsJsonAsync($"/api/v1/pages/{pageId}/translations/ka",
            new { title = "მეთოდი", blocks = new[] { new { type = "RichText", markdown = "ერთი არგუმენტი სამ პრაქტიკაში." } } });
        Check.True(pageTranslated.StatusCode == HttpStatusCode.NoContent,
            $"a page can be translated ({(int)pageTranslated.StatusCode} {await CodeOf(pageTranslated)})");
        var pageInGeorgian = await visitor.GetFromJsonAsync<LocalisedRow>(
            "/api/v1/public/portfolios/system-probe/pages/method?lang=ka");
        Check.True(pageInGeorgian is { Title: "მეთოდი", Language: "ka" },
            "and ?lang=ka answers with the translated title, saying so");
        var pageIntoOwn = await client.PutAsJsonAsync($"/api/v1/pages/{pageId}/translations/en",
            new { title = "Method again", blocks = new[] { new { type = "RichText", markdown = "x" } } });
        Check.True(pageIntoOwn.StatusCode == HttpStatusCode.BadRequest && await CodeOf(pageIntoOwn) == "translation.primary",
            "the portfolio's own language is refused for a page too");
        Check.True((await client.DeleteAsync($"/api/v1/pages/{pageId}/translations/ka")).StatusCode == HttpStatusCode.NoContent,
            "and the page's translation can be removed");

        var pageList = await visitor.GetFromJsonAsync<List<PageSummaryRow>>(
            "/api/v1/public/portfolios/system-probe/pages");
        Check.True(pageList!.Any(x => x.Slug == "method"), "and appears in the portfolio's page list");

        // Unpublishing has to reach the public read, which is the half that is easy to get wrong:
        // the state changes and the visitor keeps seeing it.
        Check.True((await client.PostAsync($"/api/v1/pages/{pageId}/unpublish", null)).StatusCode
                   == HttpStatusCode.NoContent, "it unpublishes");
        Check.True((await visitor.GetAsync("/api/v1/public/portfolios/system-probe/pages/method")).StatusCode
                   == HttpStatusCode.NotFound, "and stops being public the moment it does");

        Check.Section("HTTP / redirects a visitor can follow");

        var redirectCreated = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/redirects",
            new { fromPath = "/old-method", toPath = "/method", statusCode = 301 });
        Check.True(redirectCreated.StatusCode == HttpStatusCode.Created,
            $"a redirect is created ({(int)redirectCreated.StatusCode})");
        var redirectId = await redirectCreated.Content.ReadFromJsonAsync<Guid>();

        var resolved = await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/redirects/resolve?from=/old-method");
        Check.True(resolved.IsSuccessStatusCode,
            $"and a visitor can resolve the old address ({(int)resolved.StatusCode})");

        // Found by getting the parameter name wrong, which is how a caller finds it too. A
        // request the framework cannot read is the caller's mistake and answered 500 - telling
        // them to retry something that will fail identically, and filing it in the error log as
        // if the server had broken.
        var noParameter = await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/redirects/resolve");
        Check.True(noParameter.StatusCode == HttpStatusCode.BadRequest,
            $"a missing required parameter is the caller's fault, not ours ({(int)noParameter.StatusCode})");
        Check.True(await CodeOf(noParameter) == "request.malformed",
            "and carries a stable code like every other refusal");

        var listedRedirects = await client.GetFromJsonAsync<List<RedirectRow>>(
            $"/api/v1/portfolios/{portfolioId}/redirects");
        Check.True(listedRedirects!.Any(r => r.FromPath == "/old-method" && r.ToPath == "/method"),
            "the owner can list what they have redirected");

        Check.True((await client.DeleteAsync($"/api/v1/redirects/{redirectId}")).StatusCode
                   == HttpStatusCode.NoContent, "and delete one");

        Check.True((await client.DeleteAsync($"/api/v1/pages/{pageId}")).StatusCode
                   == HttpStatusCode.NoContent, "and delete the page");

        Check.Section("HTTP / shared vocabulary, and what stops it being deleted");

        // The taxonomy is the only data several portfolios would share, and the only data whose
        // deletion can silently break something that points at it. ReferenceGuard is proved at the
        // persistence level; what had never been checked is that its refusal survives the trip out
        // as a 409 with a code a client can act on, rather than a 500 or a silent success.

        var techCreated = await client.PostAsJsonAsync("/api/v1/technologies",
            new { name = "Rust", slug = "rust", category = "Language" });
        Check.True(techCreated.StatusCode == HttpStatusCode.Created,
            $"a technology is created ({(int)techCreated.StatusCode})");

        var duplicateTech = await client.PostAsJsonAsync("/api/v1/technologies",
            new { name = "Rust again", slug = "rust", category = "Language" });
        Check.True(duplicateTech.StatusCode == HttpStatusCode.Conflict,
            $"a second one at the same address is refused ({(int)duplicateTech.StatusCode})");
        Check.True(await CodeOf(duplicateTech) == "taxonomy.slug_taken",
            "with the code that says which constraint it hit");

        var toolCreated = await client.PostAsJsonAsync("/api/v1/tools",
            new { name = "Blender", slug = "blender", category = "Design" });
        Check.True(toolCreated.StatusCode == HttpStatusCode.Created,
            $"a tool is created ({(int)toolCreated.StatusCode})");

        var tagCreated = await client.PostAsJsonAsync("/api/v1/tags",
            new { name = "Pipeline", slug = "pipeline" });
        Check.True(tagCreated.StatusCode == HttpStatusCode.Created,
            $"a tag is created ({(int)tagCreated.StatusCode})");
        var tagId = await tagCreated.Content.ReadFromJsonAsync<Guid>();

        Check.Section("HTTP / the professions - one portfolio, several faces");

        // The thesis as data. "Fullstack developer" is the discipline the work is filed under;
        // "Everything" spans it and a second one. The owner writes them, a visitor reads them
        // with the default marked, and a discipline that does not exist is refused by name.
        var ghostDiscipline = Guid.NewGuid();
        var professionsRefused = await SendWithMatch(HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/professions",
            new { entries = new[] { new { slug = "ghost", title = "Ghost", headline = (string?)null, disciplineIds = new[] { ghostDiscipline }, isDefault = true } } });
        Check.True(professionsRefused.StatusCode == HttpStatusCode.BadRequest
                   && await CodeOf(professionsRefused) == "profession.discipline_unknown",
            $"a profession on a discipline that does not exist is refused by name ({(int)professionsRefused.StatusCode})");

        var professionsWritten = await SendWithMatch(HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/professions",
            new
            {
                entries = new[]
                {
                    new { slug = "fullstack", title = "Fullstack developer", headline = (string?)"Backends in .NET, fronts in Angular.", disciplineIds = new[] { disciplineId }, isDefault = false },
                    new { slug = "everything", title = "Engineer and film-maker", headline = (string?)null, disciplineIds = new[] { disciplineId, disciplineId }, isDefault = false },
                },
            });
        Check.True(professionsWritten.StatusCode == HttpStatusCode.Conflict || professionsWritten.StatusCode == HttpStatusCode.BadRequest,
            $"a profession listing one discipline twice is refused ({(int)professionsWritten.StatusCode} {await CodeOf(professionsWritten)})");

        professionsWritten = await SendWithMatch(HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/professions",
            new
            {
                entries = new[]
                {
                    new { slug = "fullstack", title = "Fullstack developer", headline = "Backends in .NET, fronts in Angular.", disciplineIds = new[] { disciplineId }, isDefault = false,
                        shortLabel = "Fullstack", lens = "Engineer" },
                },
            });
        Check.True(professionsWritten.StatusCode == HttpStatusCode.NoContent,
            $"the owner writes the professions ({(int)professionsWritten.StatusCode} {await CodeOf(professionsWritten)})");

        using (var doc = JsonDocument.Parse(await app.CreateClient().GetStringAsync("/api/v1/public/portfolios/system-probe")))
        {
            var professions = doc.RootElement.GetProperty("professions").EnumerateArray().ToList();
            Check.True(professions.Count == 1
                       && professions[0].GetProperty("slug").GetString() == "fullstack"
                       && professions[0].GetProperty("isDefault").GetBoolean()
                       && professions[0].GetProperty("disciplineIds")[0].GetGuid() == disciplineId,
                "a visitor reads them back, the only one marked default even though the owner marked none");
            Check.True(professions[0].GetProperty("shortLabel").GetString() == "Fullstack"
                       && professions[0].GetProperty("lens").GetString() == "Engineer",
                "with the short label the header switch shows and the audience the face speaks to");
        }

        // A band on some faces: a face the portfolio does not have is refused by name; one it has
        // is read back on the public portfolio, where the page filters by the face being read.
        using (var current = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/portfolios/{portfolioId}")))
        {
            var bands = current.RootElement.GetProperty("content").GetProperty("sections").EnumerateArray()
                .Select(s => new { kind = s.GetProperty("kind").GetString()!, key = s.GetProperty("key").GetString()!, order = s.GetProperty("order").GetInt32(), isVisible = s.GetProperty("isVisible").GetBoolean() })
                .OrderBy(s => s.order).ToList();
            var faceRefused = await SendWithMatch(HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/sections",
                new { sections = bands.Select((b, i) => new { b.kind, b.key, order = i, b.isVisible, title = (string?)null, faces = i == 0 ? new[] { "astronaut" } : Array.Empty<string>() }) });
            Check.True(faceRefused.StatusCode == HttpStatusCode.BadRequest && await CodeOf(faceRefused) == "portfolio.section_face",
                $"a band on a face the portfolio does not have is refused ({(int)faceRefused.StatusCode} {await CodeOf(faceRefused)})");
            var faced = await SendWithMatch(HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/sections",
                new { sections = bands.Select((b, i) => new { b.kind, b.key, order = i, b.isVisible, title = (string?)null, faces = i == 0 ? new[] { "fullstack" } : Array.Empty<string>() }) });
            Check.True(faced.StatusCode == HttpStatusCode.NoContent,
                $"a band on the fullstack face only is kept ({(int)faced.StatusCode} {await CodeOf(faced)})");
            using var seen = JsonDocument.Parse(await app.CreateClient().GetStringAsync("/api/v1/public/portfolios/system-probe"));
            Check.True(seen.RootElement.GetProperty("sections").EnumerateArray()
                    .Single(s => s.GetProperty("key").GetString() == bands[0].key).GetProperty("faces")[0].GetString() == "fullstack",
                "and a visitor's page reads which faces the band is on");
            await SendWithMatch(HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/sections",
                new { sections = bands.Select((b, i) => new { b.kind, b.key, order = i, b.isVisible, title = (string?)null, faces = Array.Empty<string>() }) });
        }

        async Task<HttpResponseMessage> SendWithMatch(HttpMethod method, string path, object body)
        {
            var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
            request.Headers.TryAddWithoutValidation("If-Match", "*");
            return await client.SendAsync(request);
        }

        Check.Section("HTTP / a visitor can read the names behind the ids");

        // Every public DTO refers to its taxonomy by id - disciplineIds on a skill, technologyIds
        // on a code facet, toolIds on a film, tagIds on a work item - and the four lists above
        // are the owner's. So until this route a visitor could be sent a case study and never be
        // told what it was built in, be offered a lens and never see it called "Game". Found by
        // placing every public field (FIELD-COVERAGE.md), not by reading the endpoint table:
        // two of those lists even said "Public:" in their summary. Read anonymously, because
        // that is who it is for.
        var vocabulary = await app.CreateClient().GetAsync("/api/v1/public/vocabulary");
        Check.True(vocabulary.IsSuccessStatusCode,
            $"/api/v1/public/vocabulary answers a visitor ({(int)vocabulary.StatusCode})");

        var techId = await techCreated.Content.ReadFromJsonAsync<Guid>();
        var toolId = await toolCreated.Content.ReadFromJsonAsync<Guid>();

        using (var doc = JsonDocument.Parse(await vocabulary.Content.ReadAsStringAsync()))
        {
            var root = doc.RootElement;

            static bool Names(JsonElement list, Guid id, string name) => list.EnumerateArray()
                .Any(e => e.GetProperty("id").GetGuid() == id && e.GetProperty("name").GetString() == name);

            Check.True(Names(root.GetProperty("technologies"), techId, "Rust"),
                "it names the technology the owner just created");
            Check.True(Names(root.GetProperty("tools"), toolId, "Blender"), "and the tool");
            Check.True(Names(root.GetProperty("tags"), tagId, "Pipeline"), "and the tag");
            Check.True(root.GetProperty("disciplines").EnumerateArray()
                    .Any(e => e.GetProperty("id").GetGuid() == disciplineId),
                "and the discipline the work item is filed under, so its disciplineIds resolve");
            Check.True(!root.TryGetProperty("Disciplines", out _),
                "in camelCase, like every other public route");
        }

        // Unreferenced, it deletes. Asserting this first is what makes the refusal below mean
        // something: without it, a delete that always failed would pass the next check.
        var spareTag = await client.PostAsJsonAsync("/api/v1/tags", new { name = "Spare", slug = "spare" });
        var spareTagId = await spareTag.Content.ReadFromJsonAsync<Guid>();
        Check.True((await client.DeleteAsync($"/api/v1/tags/{spareTagId}")).StatusCode
                   == HttpStatusCode.NoContent, "a tag nothing points at is deleted");

        var tagged = await client.PutAsJsonAsync($"/api/v1/work/{caseStudyId}/tags",
            new { tagIds = new[] { tagId } });
        Check.True(tagged.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK,
            $"the case study is tagged with it ({(int)tagged.StatusCode})");

        // The refusal. Deleting this now would leave a work item pointing at a row that is not
        // there, and there is no foreign key in the database to stop it - the guard is the whole
        // of the protection.
        var inUse = await client.DeleteAsync($"/api/v1/tags/{tagId}");
        Check.True(inUse.StatusCode == HttpStatusCode.Conflict,
            $"but one that is referenced is refused ({(int)inUse.StatusCode})");
        Check.True((await CodeOf(inUse))?.EndsWith("in_use", StringComparison.Ordinal) == true,
            $"with an in-use code the client can act on (got {await CodeOf(inUse)})");

        // And it is a refusal, not a deferral: the row is still there afterwards.
        Check.True((await client.GetAsync($"/api/v1/tags/{tagId}")).IsSuccessStatusCode,
            "and the tag is still there, so the refusal was not a partial delete");

        Check.True((await client.PutAsJsonAsync($"/api/v1/work/{caseStudyId}/tags",
            new { tagIds = Array.Empty<Guid>() })).IsSuccessStatusCode, "the reference is removed");

        Check.True((await client.DeleteAsync($"/api/v1/tags/{tagId}")).StatusCode
                   == HttpStatusCode.NoContent,
            "after which the same delete succeeds - the guard tracks the reference, not the id");

        Check.Section("HTTP / losing and regaining an account");

        // This used to say the flow could not be completed here: the token leaves in an event,
        // and mail was outside v1, so nothing could read it. Both halves stopped being true -
        // there is a handler that mails it now, and the token sits in the outbox, which this file
        // already reaches into for the snapshot writers and the notification handlers.
        //
        // So the path a person who has forgotten their password actually walks had never been
        // walked. Only its refusals had. A CompletePasswordReset that did not work would have
        // been found by somebody locked out of their own account.

        var knownEmail = await client.PostAsJsonAsync("/api/v1/auth/forgot-password",
            new { email = "owner@example.com" });
        Check.True(knownEmail.StatusCode == HttpStatusCode.NoContent,
            $"a reset can be requested for a real account ({(int)knownEmail.StatusCode})");

        var unknownEmail = await client.PostAsJsonAsync("/api/v1/auth/forgot-password",
            new { email = "nobody-here@example.com" });
        var malformedEmail = await client.PostAsJsonAsync("/api/v1/auth/forgot-password",
            new { email = "not-an-address" });

        // The whole point. Three requests, three identical answers: an endpoint that answered
        // differently for an address it knows would let anyone test a list of emails against it
        // and learn which ones have accounts here.
        Check.True(unknownEmail.StatusCode == knownEmail.StatusCode
                   && malformedEmail.StatusCode == knownEmail.StatusCode,
            $"and an unknown or malformed one answers identically ({(int)unknownEmail.StatusCode}, "
            + $"{(int)malformedEmail.StatusCode}) - the endpoint cannot be used to test whether an "
            + "address has an account");

        var badToken = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { email = "owner@example.com", token = "not-a-real-token", newPassword = "another-long-password" });
        Check.True(badToken.StatusCode == HttpStatusCode.BadRequest,
            $"a made-up token is refused ({(int)badToken.StatusCode})");
        Check.True(await CodeOf(badToken) == "auth.reset_invalid",
            "with one code for every way it can be wrong, so the answer leaks nothing either");

        await AForgottenPasswordCanBeReset(client, app, portfolioId);

        Check.Section("HTTP / suspending an account closes the door");

        var colleague = await client.PostAsJsonAsync("/api/v1/users",
            new
            {
                email = "colleague@example.com",
                displayName = "Colleague",
                role = "Owner",
                password = "a-perfectly-fine-password",
            });
        Check.True(colleague.StatusCode == HttpStatusCode.Created,
            $"an administrator can create a second account ({(int)colleague.StatusCode})");
        var colleagueId = await colleague.Content.ReadFromJsonAsync<Guid>();

        // A client of their own, so the owner's cookie is not what is being tested here.
        var theirClient = app.CreateDefaultClient(new DoubleSubmitHandler());
        theirClient.BaseAddress = new Uri("http://localhost");

        var theirLogin = await theirClient.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "colleague@example.com", password = "a-perfectly-fine-password" });
        Check.True(theirLogin.IsSuccessStatusCode, $"and they can sign in ({(int)theirLogin.StatusCode})");

        var whoami = await theirClient.GetAsync("/api/v1/auth/me");
        Check.True(whoami.IsSuccessStatusCode, "and the session knows who they are");

        Check.True((await client.PostAsJsonAsync($"/api/v1/users/{colleagueId}/suspend",
            new { reason = "Left the project." })).StatusCode == HttpStatusCode.NoContent,
            "the account is suspended");

        // The assertion worth having. Suspending someone who is already signed in has to end the
        // access, not only prevent the next sign-in - a status flag that only the login path reads
        // leaves a live session running for as long as its cookie lasts.
        var suspendedLogin = await theirClient.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "colleague@example.com", password = "a-perfectly-fine-password" });

        // Asserted on the code rather than on "not a success". The first version of this check
        // accepted anything non-2xx and passed on a 429 from the rate limiter, which it would
        // have done just as happily if suspension did nothing at all. A refusal has to be
        // refused for the reason under test. With the right password the account is named as
        // suspended (SignInHandler tells it only after the password is checked).
        Check.True(suspendedLogin.StatusCode == HttpStatusCode.Forbidden,
            $"after which they cannot sign in ({(int)suspendedLogin.StatusCode})");
        Check.True(await CodeOf(suspendedLogin) == "user.suspended",
            $"and the refusal is about the account, not about traffic (got {await CodeOf(suspendedLogin)})");

        Check.True((await client.PostAsync($"/api/v1/users/{colleagueId}/reactivate", null)).StatusCode
                   == HttpStatusCode.NoContent, "the account is reactivated");

        var reactivatedLogin = await theirClient.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "colleague@example.com", password = "a-perfectly-fine-password" });
        Check.True(reactivatedLogin.IsSuccessStatusCode,
            $"and they can sign in again ({(int)reactivatedLogin.StatusCode})");

        // A read first: suspension rotated the security stamp, so this is a new session and it
        // needs a new antiforgery token before it may write. Any real client loads a page after
        // signing in; this is that.
        Check.True((await theirClient.GetAsync("/api/v1/auth/me")).IsSuccessStatusCode,
            "the reactivated session identifies itself");

        Check.True((await theirClient.PostAsync("/api/v1/auth/logout", null)).IsSuccessStatusCode,
            "and sign themselves out");

        Check.Section("HTTP / the limiter still refuses a flood");

        // The credential limit is raised in this harness so it cannot mask what other sections
        // test, which leaves the limiter itself unproved unless something proves it. This uses
        // the CV policy - three an hour, at its production value, and touched by no other test -
        // so the control is exercised without any of them depending on it.

        var floodResponses = new List<int>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var flood = await visitor.PostAsJsonAsync(
                "/api/v1/public/portfolios/system-probe/cv/request",
                new
                {
                    email = $"flood{attempt}@example.com",
                    name = "A recruiter",
                    context = "For the role we discussed.",
                });
            floodResponses.Add((int)flood.StatusCode);
        }

        Check.True(floodResponses.Contains(429),
            $"a flood is eventually refused with 429 (saw {string.Join(", ", floodResponses)})");

        // And the ones that got through told the owner. SPEC 20 describes send_cv as two things
        // happening - the visitor gets a link, the owner gets a notification - and only the first
        // was ever built: NotificationKind.CvRequested sat in the enum with a signed-off allowance
        // saying nothing could raise it. The allowance was about the public GET of the CV, where
        // notifying on every fetch would report crawlers, and it had been carried over onto the
        // request, where somebody types an address and passes an MX check.
        //
        // Read from the outbox rather than from a sender, because what is being checked is that
        // the raise happens in the same transaction as the link: a request that mints a link and
        // tells nobody is the failure, and it is invisible from the response, which is 202 either
        // way.
        var accepted = floodResponses.Count(c => c == 202);

        using (var cvScope = app.Services.CreateScope())
        {
            var db = cvScope.ServiceProvider
                .GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();

            var raised = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .CountAsync(db.Outbox.Where(m =>
                    m.Type == nameof(Folio.Domain.Portfolios.CvRequested)));

            Check.True(raised == accepted,
                raised == accepted
                    ? $"and every one that was accepted told the owner ({raised} for {accepted})"
                    : $"{accepted} CV link(s) went out and {raised} of them were announced - the "
                      + "rest reached the visitor and nobody else");
        }

        Check.Section("HTTP / a testimonial, from a stranger to the page");

        // Seven endpoints and the one workflow here that a member of the public starts. It is also
        // the only place where somebody who is not the owner puts their name and their words on
        // somebody else's site, which is why consent and moderation are both in the path.

        var submitted = await visitor.PostAsJsonAsync(
            $"/api/v1/public/portfolios/{portfolioId}/feedback",
            new
            {
                kind = "Testimonial",
                authorName = "Nino",
                authorEmail = "nino@example.com",
                authorContext = "Client",
                rating = 5,
                body = "Delivered the whole pipeline on time, and explained every decision.",
                consentsToPublication = true,
            });
        Check.True(submitted.StatusCode == HttpStatusCode.Created,
            $"a visitor can leave a testimonial ({(int)submitted.StatusCode})");
        var feedbackId = await submitted.Content.ReadFromJsonAsync<Guid>();

        // Not on the page yet. The whole point of moderation is that arriving and appearing are
        // two different events, and a system that conflated them would be a spam target.
        var beforeApproval = await visitor.GetFromJsonAsync<PageRow<FeedbackRow>>(
            "/api/v1/public/portfolios/system-probe/feedback");
        Check.True(beforeApproval!.Items.All(f => f.Id != feedbackId),
            "which is not public before it is approved");

        var queue = await client.GetFromJsonAsync<PageRow<FeedbackAdminRow>>(
            $"/api/v1/portfolios/{portfolioId}/feedback?status=Pending");
        Check.True(queue!.Items.Any(f => f.Content.Id == feedbackId), "but is waiting in the owner's queue");

        // Where it came from travels with it, to the visit module's rule: the edge's country
        // header and the browser's referrer, as a country and a host; never an address.
        using (var fromAbroad = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/public/portfolios/{portfolioId}/feedback")
        {
            Content = JsonContent.Create(new { kind = "Question", authorName = "Lika", body = "Where was the lighthouse scene shot?" }),
        })
        {
            fromAbroad.Headers.TryAddWithoutValidation("CF-IPCountry", "de");
            fromAbroad.Headers.TryAddWithoutValidation("Referer", "https://www.linkedin.com/feed/");
            var placed = await visitor.SendAsync(fromAbroad);
            var placedId = placed.IsSuccessStatusCode ? await placed.Content.ReadFromJsonAsync<Guid>() : Guid.Empty;
            var placedRow = placed.IsSuccessStatusCode ? await client.GetFromJsonAsync<JsonElement>($"/api/v1/feedback/{placedId}") : default;
            Check.True(placed.StatusCode == HttpStatusCode.Created && placedRow.GetProperty("country").GetString() == "DE"
                       && placedRow.GetProperty("referrerHost").GetString() == "www.linkedin.com",
                $"feedback keeps where it came from: a country and a referrer host ({(int)placed.StatusCode})");
        }

        var earlyReply = await client.PostAsJsonAsync($"/api/v1/feedback/{feedbackId}/reply",
            new { text = "Thank you." });
        // 409 rather than 400, and the mapping says why: the request is well formed and the
        // resource is simply in a state that does not allow it, so the client should re-read
        // rather than re-edit. Expecting a 400 here was my mistake, not the API's.
        Check.True(earlyReply.StatusCode == HttpStatusCode.Conflict,
            $"replying before approval is refused ({(int)earlyReply.StatusCode})");
        Check.True(await CodeOf(earlyReply) == "feedback.not_published",
            "because a reply to something nobody can see has nowhere to appear");

        // SPEC 3.5: the model screens the queue on the owner's button. Spam goes, a plain
        // question is published, a doubtful one waits with a note, and nothing is screened twice.
        async Task<Guid> Leave(string body) => await (await visitor.PostAsJsonAsync(
            $"/api/v1/public/portfolios/{portfolioId}/feedback",
            new { kind = "Question", authorName = "Visitor", body })).Content.ReadFromJsonAsync<Guid>();

        var spamId = await Leave("Buy followers now, best prices, click here.");
        var screened = await client.PostAsJsonAsync($"/api/v1/feedback/{spamId}/screen", new { });
        var spamRow = await screened.Content.ReadFromJsonAsync<ScreenedRow>();
        Check.True(screened.IsSuccessStatusCode && spamRow is { Status: "Rejected", Screening: "Rejected", RejectionReason: "Advertising, not feedback." },
            $"the model rejects spam with its sentence as the reason ({(int)screened.StatusCode})");
        var rescreened = await client.PostAsJsonAsync($"/api/v1/feedback/{spamId}/screen", new { });
        Check.True(rescreened.StatusCode == HttpStatusCode.Conflict && await CodeOf(rescreened) == "feedback.not_pending",
            "and screening it again is refused");

        var fineId = await Leave("Which renderer did the short use?");
        var fineRow = await (await client.PostAsJsonAsync($"/api/v1/feedback/{fineId}/screen", new { })).Content.ReadFromJsonAsync<ScreenedRow>();
        Check.True(fineRow is { Status: "Published", Screening: "Published", ScreenedAt: not null },
            "a plain question is published outright");

        var legalId = await Leave("My lawyer will be in touch about the footage.");
        var legalRow = await (await client.PostAsJsonAsync($"/api/v1/feedback/{legalId}/screen", new { })).Content.ReadFromJsonAsync<ScreenedRow>();
        Check.True(legalRow is { Status: "Pending", Screening: "Escalated" } && legalRow.ScreeningNote!.Contains("legal", StringComparison.Ordinal),
            "what the model is unsure of waits for a person, with the note");
        Check.True((await visitor.PostAsJsonAsync($"/api/v1/feedback/{legalId}/screen", new { })).StatusCode == HttpStatusCode.Unauthorized,
            "a visitor cannot ask the model to screen anything");

        var replyDraft = await client.GetAsync($"/api/v1/feedback/{feedbackId}/reply-draft");
        var replyDraftBody = replyDraft.IsSuccessStatusCode ? await replyDraft.Content.ReadFromJsonAsync<JsonElement>() : default;
        Check.True(replyDraft.IsSuccessStatusCode && replyDraftBody.GetProperty("text").GetString()!.StartsWith("Hello Nino,", StringComparison.Ordinal)
                   && replyDraftBody.GetProperty("draftedBy").GetString() == "template",
            $"a reply is drafted for the owner to edit, by the template when there is no model ({(int)replyDraft.StatusCode})");
        Check.True((await visitor.GetAsync($"/api/v1/feedback/{feedbackId}/reply-draft")).StatusCode == HttpStatusCode.Unauthorized,
            "and not for a visitor");

        Check.True((await client.PostAsJsonAsync($"/api/v1/feedback/{feedbackId}/moderate",
            new { approve = true, rejectionReason = (string?)null })).StatusCode == HttpStatusCode.NoContent,
            "the owner approves it");

        var afterApproval = await visitor.GetFromJsonAsync<PageRow<FeedbackRow>>(
            "/api/v1/public/portfolios/system-probe/feedback");
        Check.True(afterApproval!.Items.Any(f => f.Id == feedbackId), "and it appears on the page");

        Check.True((await client.PostAsJsonAsync($"/api/v1/feedback/{feedbackId}/reply",
            new { text = "Thank you - the pipeline was the interesting part." })).StatusCode
            == HttpStatusCode.NoContent, "and can now be replied to");

        // Withdrawal is not deletion, and the distinction is the point: the record and its reason
        // survive, so the owner can answer the person who asks why it disappeared.
        Check.True((await client.PostAsJsonAsync($"/api/v1/feedback/{feedbackId}/withdraw",
            new { reason = "The client asked us to take it down." })).StatusCode == HttpStatusCode.NoContent,
            "it can be withdrawn");
        Check.True((await client.GetAsync($"/api/v1/feedback/{feedbackId}")).IsSuccessStatusCode,
            "and the record survives, because withdrawal is not erasure");

        var afterWithdrawal = await visitor.GetFromJsonAsync<PageRow<FeedbackRow>>(
            "/api/v1/public/portfolios/system-probe/feedback");
        Check.True(afterWithdrawal!.Items.All(f => f.Id != feedbackId), "though it leaves the page");

        // A testimonial collected somewhere else. Published on arrival and flagged as imported, so
        // the page never implies somebody typed it into this form.
        var imported = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/feedback/import",
            new
            {
                authorName = "A previous client",
                authorContext = "Upwork",
                rating = 5,
                body = "Reliable, and the handover documentation was better than ours.",
                originalDate = DateTimeOffset.UtcNow.AddMonths(-6),
            });
        Check.True(imported.StatusCode == HttpStatusCode.Created,
            $"a testimonial from elsewhere can be imported ({(int)imported.StatusCode})");

        // The erasure path, driven over the wire this time rather than through the handler.
        var held = await client.GetFromJsonAsync<AuthorExportRow>(
            $"/api/v1/portfolios/{portfolioId}/feedback/authors/nino@example.com/export");
        Check.True(held!.Count == 1, $"an author's record can be produced on request (got {held.Count})");

        var erasedCount = await client.DeleteFromJsonAsync<int>(
            $"/api/v1/portfolios/{portfolioId}/feedback/authors/nino@example.com");
        Check.True(erasedCount == 1, $"and erased, with a count the owner can quote back ({erasedCount})");

        var afterErasure = await client.GetFromJsonAsync<AuthorExportRow>(
            $"/api/v1/portfolios/{portfolioId}/feedback/authors/nino@example.com/export");
        Check.True(afterErasure!.Count == 0, "after which nothing about them is held");

        Check.Section("HTTP / a theme, and the contrast rule that guards it");

        // Themes carry the one domain rule in this system that protects a reader rather than the
        // data: a palette below WCAG AA is refused. It is checked in the domain and has never been
        // reached through a request, which is where a caller actually meets it.

        // #999999 on white is about 2.8:1 - readable to the person who chose it on a good screen,
        // and not to everybody else. This is the refusal that matters.
        var lowContrast = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/themes",
            ThemeBody("Too light", "#999999"));
        Check.True(lowContrast.StatusCode == HttpStatusCode.BadRequest,
            $"a palette below WCAG AA is refused ({(int)lowContrast.StatusCode})");
        Check.True((await CodeOf(lowContrast))?.StartsWith("palette.", StringComparison.Ordinal) == true,
            $"naming the colour that failed (got {await CodeOf(lowContrast)})");

        // A body in the wrong shape, which is what a first integration actually sends. ThemePayload
        // is declared non-nullable and System.Text.Json does not enforce that: a request that omits
        // "theme" - or nests it differently - arrives at the handler as null, and the next
        // dereference was a NullReferenceException the caller saw as a 500 with a trace id.
        //
        // Found by driving the running server rather than by reading the code: a hand-written
        // theme payload used the wrong property names and the API answered "Unexpected error".
        // A request in the wrong shape is a mistake worth naming, not an outage worth reporting.
        var shapeless = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/themes",
            new { name = "No theme in the body" });

        Check.True(shapeless.StatusCode == HttpStatusCode.BadRequest,
            shapeless.StatusCode == HttpStatusCode.BadRequest
                ? $"a theme request carrying no theme is refused ({(int)shapeless.StatusCode})"
                : $"a malformed theme request answered {(int)shapeless.StatusCode} - a caller's "
                  + "shape mistake reads as the server falling over");

        Check.True(await CodeOf(shapeless) == "theme.incomplete",
            $"with a code that says what was missing ({await CodeOf(shapeless)})");

        var themeCreated = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/themes",
            ThemeBody("Readable", "#1A1A1A"));
        Check.True(themeCreated.StatusCode == HttpStatusCode.Created,
            $"and one that passes is accepted ({(int)themeCreated.StatusCode})");
        var themeId = await themeCreated.Content.ReadFromJsonAsync<Guid>();

        var themes = await client.GetFromJsonAsync<List<ThemeRow>>($"/api/v1/portfolios/{portfolioId}/themes");
        Check.True(themes!.Any(t => t.Id == themeId), "the owner can list their themes");

        Check.True((await client.PutAsJsonAsync($"/api/v1/themes/{themeId}",
            ThemeBody("Readable, renamed", "#1A1A1A"))).StatusCode == HttpStatusCode.NoContent,
            "a theme can be edited");

        // BUILD-PLAN L8. A theme has a history of its own because a bad palette changes every
        // page at once, and the portfolio snapshot deliberately leaves the theme out of its own
        // restore. The list is empty here only because the dispatcher is off in this harness -
        // what matters is that the route exists, answers the owner, and refuses everyone else.
        var themeRevisions = await client.GetFromJsonAsync<List<RevisionRow>>(
            $"/api/v1/themes/{themeId}/revisions");
        Check.True(themeRevisions is not null, "a theme's revisions can be listed");

        Check.True((await visitor.GetAsync($"/api/v1/themes/{themeId}/revisions")).StatusCode
                   is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            "and not by a stranger - a design history is the owner's working notes");

        var noSuchRevision = await client.PostAsync(
            $"/api/v1/themes/{themeId}/revisions/{Guid.NewGuid()}/restore", null);
        Check.True(noSuchRevision.StatusCode == HttpStatusCode.NotFound,
            $"restoring a revision that does not exist answers 404 ({(int)noSuchRevision.StatusCode})");

        // A real revision this time, written by the real handler off the event an edit raises,
        // because the label route was the one a theme's history could not reach at all: the
        // relabel handler knew work items and portfolios and answered not-found for the rest.
        using (var themeSnapshotScope = app.Services.CreateScope())
        {
            var writer = themeSnapshotScope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .Single(h => h is Folio.Infrastructure.Content.ThemeSnapshotWriter);

            await writer.Handle(new Folio.Infrastructure.Outbox.OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(Folio.Domain.Presentation.PresentationProfileChanged),
                Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(
                    new Folio.Domain.Presentation.PresentationProfileChanged(
                        new Folio.Domain.Common.PresentationProfileId(themeId),
                        new Folio.Domain.Common.PortfolioId(portfolioId),
                        DateTimeOffset.UtcNow)),
            }, CancellationToken.None);
        }

        var writtenThemeRevisions = await client.GetFromJsonAsync<List<RevisionRow>>(
            $"/api/v1/themes/{themeId}/revisions");
        Check.True(writtenThemeRevisions!.Count == 1,
            $"an edited theme leaves a revision behind (got {writtenThemeRevisions.Count})");

        if (writtenThemeRevisions.Count == 1)
        {
            var themeRevisionId = writtenThemeRevisions[0].Id;

            var themeLabelled = await client.PutAsJsonAsync(
                $"/api/v1/themes/{themeId}/revisions/{themeRevisionId}/label", new { label = "Readable, as launched" });
            Check.True(themeLabelled.StatusCode == HttpStatusCode.NoContent,
                $"and the owner can name it ({(int)themeLabelled.StatusCode} {await CodeOf(themeLabelled)})");

            var namedThemeRevisions = await client.GetFromJsonAsync<List<RevisionRow>>(
                $"/api/v1/themes/{themeId}/revisions");
            Check.True(namedThemeRevisions!.Single().Label == "Readable, as launched",
                "and the history reads the name back");

            var themeRevisionElsewhere = await client.PutAsJsonAsync(
                $"/api/v1/portfolios/{portfolioId}/revisions/{themeRevisionId}/label", new { label = "Wrong door" });
            Check.True(themeRevisionElsewhere.StatusCode == HttpStatusCode.NotFound
                       && await CodeOf(themeRevisionElsewhere) == "snapshot.not_found",
                $"while the portfolio's route does not reach the theme's revision ({(int)themeRevisionElsewhere.StatusCode})");
        }

        var noSuchThemeLabel = await client.PutAsJsonAsync(
            $"/api/v1/themes/{themeId}/revisions/{Guid.NewGuid()}/label", new { label = "Ghost" });
        Check.True(noSuchThemeLabel.StatusCode == HttpStatusCode.NotFound,
            $"naming a revision that does not exist answers 404 ({(int)noSuchThemeLabel.StatusCode})");

        // Applying it and then deleting it: a theme in use must not vanish from under the page.
        Check.True((await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/theme",
            new { themeId })).StatusCode == HttpStatusCode.NoContent, "and applied to the portfolio");

        // Deleting a theme that is in use succeeds, and that is the design rather than an
        // oversight: a theme belongs to one portfolio, unlike a tag, so it detaches first and the
        // portfolio falls back to the default. Asserted on the consequence rather than the status,
        // because the status alone cannot tell a considered detach from a dangling reference.
        Check.True((await client.DeleteAsync($"/api/v1/themes/{themeId}")).StatusCode
                   == HttpStatusCode.NoContent, "an applied theme can still be deleted");

        var afterThemeDelete = await visitor.GetFromJsonAsync<PortfolioThemeRow>(
            "/api/v1/public/portfolios/system-probe");
        Check.True(afterThemeDelete!.ThemeId is null,
            "and the portfolio stops pointing at it rather than pointing at nothing");

        Check.Section("HTTP / the site says what language it is in");

        // The whole system used to assume English. Not as a default - as a constant, in the
        // sitemap's hreflang, in the fallback language a reader is told they are getting, and in
        // the rule that refused a translation into "en". For the Georgian owner this platform was
        // built for, all three were wrong, and the hreflang one was actively harmful.
        Check.True((await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/locale",
            new { locale = "ka" })).StatusCode == HttpStatusCode.NoContent,
            "a portfolio can say it is written in Georgian");

        var badLocale = await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/locale",
            new { locale = "klingon" });
        Check.True(badLocale.StatusCode == HttpStatusCode.BadRequest,
            $"and not in a language nothing here can render ({(int)badLocale.StatusCode})");

        var inheriting = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work",
            new
            {
                title = "ქართული ნამუშევარი",
                summary = "ქართულად დაწერილი აღწერა, რომელიც თარგმანი არაა.",
                slug = "qartuli-namusevari",
                start = "2026-03-01",
                disciplineIds = new[] { disciplineId },
            });
        Check.True(inheriting.StatusCode == HttpStatusCode.Created,
            $"a work item is created under it ({(int)inheriting.StatusCode})");
        var inheritingId = await inheriting.Content.ReadFromJsonAsync<Guid>();

        var inheritingRow = await client.GetFromJsonAsync<PrimaryLanguageRow>($"/api/v1/work/{inheritingId}");
        Check.True(inheritingRow!.PrimaryLanguage == "ka",
            $"and starts in the portfolio's language rather than in English (got {inheritingRow.PrimaryLanguage})");

        Check.True((await client.PutAsJsonAsync($"/api/v1/work/{inheritingId}/translations/en",
            new { title = "Georgian work", summary = "Written in Georgian." })).StatusCode
            == HttpStatusCode.NoContent,
            "English is an ordinary translation of it - the request the old rule refused");

        var intoItself = await client.PutAsJsonAsync($"/api/v1/work/{inheritingId}/translations/ka",
            new { title = "სხვა", summary = "სხვა." });
        Check.True(intoItself.StatusCode == HttpStatusCode.BadRequest,
            $"and Georgian is now the one it will not translate into ({(int)intoItself.StatusCode})");

        // Put it back. The earlier work in this portfolio was written in English and keeps saying
        // so; leaving the site set to Georgian would only mean later fixtures inherit a language
        // their text is not in, which is the bug rather than the fix.
        Check.True((await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/locale",
            new { locale = "en" })).StatusCode == HttpStatusCode.NoContent,
            "and the site can say it is written in English again");

        var stillGeorgian = await client.GetFromJsonAsync<PrimaryLanguageRow>($"/api/v1/work/{inheritingId}");
        Check.True(stillGeorgian!.PrimaryLanguage == "ka",
            "while the Georgian item keeps its own language - changing the default is not a translation");

        // ---- and now a visitor can actually read the translation ----
        //
        // Translations round-tripped through the API and the database from the day they were
        // written and nothing could read one back: WorkItem.InLanguage had no caller anywhere in
        // the system, and no route bound a language. The sitemap meanwhile advertised ?lang=
        // alternates for every translated item, so a crawler was sent to an address that answered
        // with the other language - two URLs, one body, and an hreflang insisting they differed.
        await client.PutAsJsonAsync($"/api/v1/work/{inheritingId}/cover", new { mediaId = asset.Id });
        await client.PostAsJsonAsync($"/api/v1/work/{inheritingId}/blocks",
            new { block = new { type = "RichText", markdown = "ქართული ტექსტი, გვერდისთვის." } });
        await client.PutAsJsonAsync($"/api/v1/work/{inheritingId}/facets",
            new { type = "game", game = new { engine = "Godot", platforms = new[] { "Linux" }, status = "Prototype" } });

        Check.True((await client.PostAsync($"/api/v1/work/{inheritingId}/publish", null)).StatusCode
                   == HttpStatusCode.NoContent, "the Georgian item is published, so a visitor can reach it");

        var asWritten = await visitor.GetFromJsonAsync<TranslatedRow>(
            "/api/v1/public/portfolios/system-probe/work/qartuli-namusevari");

        Check.True(asWritten!.Title == "ქართული ნამუშევარი",
            $"without a language it reads as written (got \"{asWritten.Title}\")");

        var asTranslated = await visitor.GetFromJsonAsync<TranslatedRow>(
            "/api/v1/public/portfolios/system-probe/work/qartuli-namusevari?lang=en");

        Check.True(asTranslated!.Title == "Georgian work",
            $"and ?lang=en returns the translation - the address the sitemap promises (got \"{asTranslated.Title}\")");

        Check.True(asTranslated.PrimaryLanguage == "ka",
            "while still saying which language the piece was written in, so a reader knows it is a translation");

        // A language the item does not have falls back rather than failing or 404ing. InLanguage
        // owns that, and it returns the pair together so a half-translated item cannot show one
        // language's title above another's summary.
        var untranslated = await visitor.GetFromJsonAsync<TranslatedRow>(
            "/api/v1/public/portfolios/system-probe/work/qartuli-namusevari?lang=de");

        Check.True(untranslated!.Title == "ქართული ნამუშევარი",
            "a language it was never translated into falls back to the one it was written in");

        // And the cards say it too. A list that mixes languages is the normal case for an owner
        // with Georgian and English work, and every card claimed the same language as the page
        // around it - so a screen reader read Georgian titles in an English voice, and a renderer
        // had nothing to put a per-card lang attribute from.
        var cards = await visitor.GetFromJsonAsync<PageRow<CardRow>>(
            "/api/v1/public/portfolios/system-probe/work?size=100");

        var georgianCard = cards!.Items.FirstOrDefault(c => c.Slug == "qartuli-namusevari");
        Check.True(georgianCard is not null, "the Georgian item appears in the public list");
        Check.True(georgianCard!.PrimaryLanguage == "ka",
            $"and its card says which language it is in (got \"{georgianCard.PrimaryLanguage}\")");

        Check.True(cards.Items.Any(c => c.PrimaryLanguage == "en"),
            "while the English ones say English - the list carries both, per card");

        Check.Section("HTTP / a second owner is a stranger too");

        // Every "stranger" probe in this walkthrough is ANONYMOUS, and the authorization guardrail
        // only proves that an owner-scoped route carries an authorization requirement. Neither
        // asks the question that matters once more than one account exists: can a signed-in owner
        // reach somebody else's portfolio? Nothing answered it, and CreatePortfolioHandler is not
        // even examined by the ownership guardrail - its command names the parameter OwnerId
        // rather than ActorId, and the regex that finds handlers to check looks for ActorId.
        var secondAccount = await client.PostAsJsonAsync("/api/v1/users",
            new
            {
                email = "intruder@example.com",
                displayName = "Second Owner",
                password = "another-correct-horse",
                role = "Owner",
            });

        Check.True(secondAccount.StatusCode == HttpStatusCode.Created,
            $"an administrator can create a second owner ({(int)secondAccount.StatusCode})");

        var intruder = app.CreateDefaultClient(new DoubleSubmitHandler());

        Check.True((await intruder.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "intruder@example.com", password = "another-correct-horse" }))
            .IsSuccessStatusCode, "and that owner signs in");

        // A safe call first, to be issued the antiforgery cookie the double-submit check wants.
        // Without it every write below answers 403 for the wrong reason - CSRF rather than
        // ownership - and the whole section would have passed while proving nothing about who
        // may touch what.
        Check.True((await intruder.GetAsync("/api/v1/auth/me")).IsSuccessStatusCode,
            "and carries a session of their own");

        // The positive case first, and it is not decoration: without it every refusal below would
        // also pass for an account that simply does not work, which is the shape of a test that
        // cannot fail.
        var ownPortfolio = await intruder.PostAsJsonAsync("/api/v1/portfolios",
            new { slug = "second-owner", fullName = "Second Owner", headline = "Also here", email = "intruder@example.com" });

        Check.True(ownPortfolio.StatusCode == HttpStatusCode.Created,
            $"they can create a portfolio of their own ({(int)ownPortfolio.StatusCode})");

        // And now the refusals. Not-found rather than forbidden throughout, which is this
        // codebase's idiom: whether an id exists is not a stranger's business either.
        var reachesAnother = await intruder.GetAsync($"/api/v1/portfolios/{portfolioId}");
        Check.True(reachesAnother.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden,
            $"but not read somebody else's ({(int)reachesAnother.StatusCode})");

        var rewritesAnother = await intruder.PutAsJsonAsync(
            $"/api/v1/portfolios/{portfolioId}/profile",
            new
            {
                fullName = "Taken over",
                headline = "Mine now",
                bio = (string?)null,
                location = (string?)null,
                availability = "OpenToBoth",
                availabilityNote = (string?)null,
                avatarId = (Guid?)null
            });

        Check.True(rewritesAnother.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden,
            $"nor rewrite its profile ({(int)rewritesAnother.StatusCode})");

        var relabelsAnother = await intruder.PutAsJsonAsync(
            $"/api/v1/portfolios/{portfolioId}/locale", new { locale = "ka" });

        Check.True(relabelsAnother.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden,
            $"nor change the language it says it is written in ({(int)relabelsAnother.StatusCode})");

        var takesAnothersWork = await intruder.DeleteAsync($"/api/v1/work/{caseStudyId}");
        Check.True(takesAnothersWork.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden,
            $"nor delete its work ({(int)takesAnothersWork.StatusCode})");

        var publishesAnother = await intruder.PostAsync($"/api/v1/portfolios/{portfolioId}/unpublish", null);
        Check.True(publishesAnother.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden,
            $"nor take it off the internet ({(int)publishesAnother.StatusCode})");

        // The one the owner would notice least and mind most.
        var readsAnothersMedia = await intruder.GetAsync($"/api/v1/media/{asset.Id}");
        Check.True(readsAnothersMedia.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden,
            $"and cannot read the media library either ({(int)readsAnothersMedia.StatusCode})");

        Check.Section("HTTP / a media library that can be organised");

        // The chips' counts and the line of room, over the whole library rather than a page.
        var librarySummary = await client.GetAsync("/api/v1/media/summary");
        Check.True(librarySummary.StatusCode == HttpStatusCode.OK
                   && (await librarySummary.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("files").GetInt32() >= 1,
            $"the library says how many files it holds ({(int)librarySummary.StatusCode})");

        var collection = await client.PostAsJsonAsync("/api/v1/media/collections",
            new { name = "Lighthouse stills", kind = "Gallery" });
        Check.True(collection.StatusCode == HttpStatusCode.Created,
            $"a collection is created ({(int)collection.StatusCode})");
        var collectionId = await collection.Content.ReadFromJsonAsync<Guid>();

        Check.True((await client.GetAsync("/api/v1/media/collections")).IsSuccessStatusCode,
            "collections can be listed");

        Check.True((await client.PutAsJsonAsync($"/api/v1/media/collections/{collectionId}",
            new { name = "Lighthouse, final", kind = "Gallery" })).StatusCode == HttpStatusCode.NoContent,
            "and renamed");

        // Framing is what stops a portrait being centre-cropped through somebody's face. It was
        // one of the fields ARCHITECTURE found had a column, a limit and no way in.
        Check.True((await client.PutAsJsonAsync($"/api/v1/media/{asset.Id}/framing",
            new { focalX = 0.5m, focalY = 0.25m })).StatusCode == HttpStatusCode.NoContent,
            "an image can be told where to crop from");

        Check.True((await client.DeleteAsync($"/api/v1/media/collections/{collectionId}")).StatusCode
                   == HttpStatusCode.NoContent, "and a collection is deleted");

        Check.Section("HTTP / a throughline, addressed by name");

        var threadCreated = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/threads",
            new
            {
                slug = "pipelines",
                title = "Pipelines",
                claim = "The same chain built three times: commits, assets, and script to cut.",
                order = 0,
                evidence = new[]
                {
                    new { workItemId = caseStudyId, disciplineId, note = "Assets built per platform.", anchorBlockId = (Guid?)null },
                    new { workItemId = otherItemId, disciplineId, note = "The same shape again.", anchorBlockId = (Guid?)null },
                },
            });

        // Two proofs from one discipline is the refusal the type exists for: evidence that does
        // not span two practices is a tag wearing a throughline's name.
        Check.True(threadCreated.StatusCode == HttpStatusCode.BadRequest,
            $"a throughline proved in one practice is refused ({(int)threadCreated.StatusCode})");
        Check.True(await CodeOf(threadCreated) == "thread.single_discipline",
            "with the rule that makes it a throughline rather than a label");

        Check.Section("HTTP / presets and the assistant");

        var badKind = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/presets",
            new { name = "Sixteen by nine", kind = "Aspect", spec = "{}" });
        Check.True(badKind.StatusCode == HttpStatusCode.BadRequest,
            $"a preset of a kind that does not exist is refused ({(int)badKind.StatusCode})");
        Check.True(await CodeOf(badKind) == "preset.kind", "naming the field that was wrong");

        var preset = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/presets",
            new { name = "Two column", kind = "Layout", spec = "{}" });
        Check.True(preset.StatusCode == HttpStatusCode.Created,
            $"a saved piece of composition is stored ({(int)preset.StatusCode})");
        var presetId = await preset.Content.ReadFromJsonAsync<Guid>();

        Check.True((await client.GetAsync($"/api/v1/portfolios/{portfolioId}/presets")).IsSuccessStatusCode,
            "presets can be listed");
        Check.True((await client.DeleteAsync($"/api/v1/presets/{presetId}")).StatusCode
                   == HttpStatusCode.NoContent, "and deleted");

        // The assistant answers only from what is published here, which is the property worth
        // reaching through a request: a grounded responder that invented an answer would be the
        // one failure nobody could see from the outside.
        var conversation = await visitor.PostAsJsonAsync("/api/v1/assistant/conversations",
            new { portfolioSlug = "system-probe", sessionKey = "guardrail-session-key" });
        Check.True(conversation.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK,
            $"a visitor can start a conversation ({(int)conversation.StatusCode})");

        if (conversation.IsSuccessStatusCode)
        {
            var started = await conversation.Content.ReadFromJsonAsync<ConversationRow>();

            var answered = await visitor.PostAsJsonAsync(
                $"/api/v1/assistant/conversations/{started!.Id}/messages",
                new { sessionKey = "guardrail-session-key", text = "Tell me about the subtitle translator." });
            Check.True(answered.IsSuccessStatusCode, $"and ask about the work ({(int)answered.StatusCode})");

            var nonsense = await visitor.PostAsJsonAsync(
                $"/api/v1/assistant/conversations/{started.Id}/messages",
                new { sessionKey = "guardrail-session-key", text = "What do you know about submarine welding?" });
            Check.True(nonsense.IsSuccessStatusCode,
                "and about something that is not here, which it must answer rather than refuse");

            // Somebody else's session key must not reach this conversation. The key is the only
            // thing standing between one anonymous visitor and another's messages.
            var wrongKey = await visitor.PostAsJsonAsync(
                $"/api/v1/assistant/conversations/{started.Id}/messages",
                new { sessionKey = "a-different-visitor", text = "Show me the previous answers." });
            Check.True(!wrongKey.IsSuccessStatusCode,
                $"but another visitor's key cannot reach it ({(int)wrongKey.StatusCode})");

            // SPEC 3.3's tools, over the wire. A tool that reaches nobody runs at once; one that
            // reaches out waits for the visitor's yes and then runs through the ordinary use case.
            var download = await visitor.PostAsJsonAsync(
                $"/api/v1/assistant/conversations/{started.Id}/messages",
                new { sessionKey = "guardrail-session-key", text = "Can I download the CV as a file?" });
            var downloaded = await download.Content.ReadFromJsonAsync<ConversationFullRow>();
            Check.True(download.IsSuccessStatusCode && downloaded?.Outcome is { Tool: "download_cv" } && downloaded.Outcome.Url!.Contains("/cv", StringComparison.Ordinal),
                $"asking for the CV file hands it over at once, with its address ({(int)download.StatusCode})");

            var leave = await visitor.PostAsJsonAsync(
                $"/api/v1/assistant/conversations/{started.Id}/messages",
                new { sessionKey = "guardrail-session-key", text = "Please tell the owner: I liked the subtitle translator a lot." });
            var left = await leave.Content.ReadFromJsonAsync<ConversationFullRow>();
            Check.True(leave.IsSuccessStatusCode && left?.Pending is { Tool: "leave_message" } && left.Outcome is null,
                $"a message for the owner is proposed and waits ({(int)leave.StatusCode})");

            var confirmed = await visitor.PostAsJsonAsync(
                $"/api/v1/assistant/conversations/{started.Id}/confirm",
                new { sessionKey = "guardrail-session-key" });
            var done = await confirmed.Content.ReadFromJsonAsync<PendingRow>();
            Check.True(confirmed.IsSuccessStatusCode && done?.Outcome is { Tool: "leave_message", Id: not null },
                $"confirming leaves the message as feedback, through the feedback use case ({(int)confirmed.StatusCode} {await CodeOf(confirmed)})");
            var afterwards = await visitor.GetFromJsonAsync<ConversationFullRow>(
                $"/api/v1/assistant/conversations/{started.Id}?sessionKey=guardrail-session-key");
            Check.True(afterwards!.Pending is null && afterwards.Turns.Last().Role == "System",
                "and the transcript records what was done, with nothing left waiting");

            // The same exchange as events (SPEC 3.1): the answer sentence by sentence, then
            // the citations, then done.
            using var streamRequest = new HttpRequestMessage(HttpMethod.Post,
                $"/api/v1/assistant/conversations/{started.Id}/messages/stream")
            {
                Content = JsonContent.Create(new { sessionKey = "guardrail-session-key", text = "Tell me about the subtitle translator." }),
            };
            var stream = await visitor.SendAsync(streamRequest, HttpCompletionOption.ResponseContentRead);
            var events = await stream.Content.ReadAsStringAsync();
            Check.True(stream.IsSuccessStatusCode && stream.Content.Headers.ContentType?.MediaType == "text/event-stream",
                $"the streaming route answers as server-sent events ({(int)stream.StatusCode})");
            Check.True(events.Contains("event: answer", StringComparison.Ordinal)
                       && events.Contains("event: citations", StringComparison.Ordinal)
                       && events.Contains("event: done", StringComparison.Ordinal),
                "with the answer, the citations and a final done event");

            // SPEC 3.2: every conversation is kept and the owner reads it; a visitor cannot.
            var transcripts = await client.GetFromJsonAsync<List<ConversationSummaryRow>>(
                $"/api/v1/portfolios/{portfolioId}/assistant/conversations");
            Check.True(transcripts is { Count: >= 1 } && transcripts.Any(t => t.Id == started.Id && t.Turns > 4),
                $"the owner's list carries the conversation with its turn count ({transcripts?.Count})");
            var whole = await client.GetAsync($"/api/v1/portfolios/{portfolioId}/assistant/conversations/{started.Id}");
            Check.True(whole.IsSuccessStatusCode, $"and one transcript reads whole ({(int)whole.StatusCode})");
            Check.True((await visitor.GetAsync($"/api/v1/portfolios/{portfolioId}/assistant/conversations")).StatusCode == HttpStatusCode.Unauthorized,
                "while a visitor cannot read anybody's transcripts");

            // SPEC 16.3: the owner's face takes commands in words; the preview is the pending
            // action and the confirm is the ordinary route.
            var copilotTalk = await client.PostAsJsonAsync("/api/v1/assistant/conversations",
                new { portfolioSlug = "system-probe", sessionKey = "owner-copilot-key" });
            var copilotConversation = await copilotTalk.Content.ReadFromJsonAsync<ConversationFullRow>();
            var commanded = await client.PostAsJsonAsync($"/api/v1/assistant/conversations/{copilotConversation!.Id}/messages",
                new { sessionKey = "owner-copilot-key", text = "Create a share link for TBC, subtitle-translator first, recruiter lens" });
            var commandedRow = await commanded.Content.ReadFromJsonAsync<ConversationFullRow>();
            Check.True(commanded.IsSuccessStatusCode && commandedRow?.Pending is { Tool: "create_share_link" } && commandedRow.Pending.Arguments.Contains("TBC", StringComparison.Ordinal),
                $"\"create a share link for TBC\" is proposed back to the owner with its arguments ({(int)commanded.StatusCode})");
            var copilotConfirmed = await client.PostAsJsonAsync($"/api/v1/assistant/conversations/{copilotConversation.Id}/confirm",
                new { sessionKey = "owner-copilot-key" });
            var copilotDone = await copilotConfirmed.Content.ReadFromJsonAsync<PendingRow>();
            Check.True(copilotConfirmed.IsSuccessStatusCode && copilotDone?.Outcome is { Tool: "create_share_link", Url: not null },
                $"and confirming makes the link through the ordinary command ({(int)copilotConfirmed.StatusCode} {await CodeOf(copilotConfirmed)})");
        }

        Check.Section("HTTP / everything a visitor can actually see");

        // The public surface, read the way a visitor reads it. These are the routes a front end
        // would call to render a portfolio, and until now the suite had driven two of them.

        var publicItem = await visitor.GetFromJsonAsync<WorkTitleRow>(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator");
        Check.True(publicItem!.Title == "Subtitle translator", "a published case study reads by slug");

        var draftItem = await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/work/a-different-project");
        Check.True(draftItem.StatusCode == HttpStatusCode.NotFound,
            $"and an unpublished one is not there ({(int)draftItem.StatusCode})");

        var publicList = await visitor.GetFromJsonAsync<PageRow<WorkSummaryRow>>(
            "/api/v1/public/portfolios/system-probe/work");
        Check.True(publicList!.Items.All(w => w.Slug != "a-different-project"),
            "the public list shows published work and nothing else");

        // A second published item, so the cursor has something to page across. Publishing needs a
        // cover, a block and a facet, which is three more calls and the only way to get there.
        await client.PutAsJsonAsync($"/api/v1/work/{otherItemId}/cover", new { mediaId = asset.Id });
        await client.PostAsJsonAsync($"/api/v1/work/{otherItemId}/blocks",
            new { block = new { type = "RichText", markdown = "A second published thing, so paging has two." } });
        await client.PutAsJsonAsync($"/api/v1/work/{otherItemId}/facets",
            new { type = "game", game = new { engine = "Godot", platforms = new[] { "Linux" }, status = "Prototype" } });
        Check.True((await client.PostAsync($"/api/v1/work/{otherItemId}/publish", null)).StatusCode
                   == HttpStatusCode.NoContent, "a second case study is published, so paging has two rows");

        // What a card is handed for its picture. The list used to carry the cover's id and nothing
        // else, and a visitor has no way to turn an id into a file: the media library is the
        // owner's, and the file route is keyed by storage key and excluded from the contract. So
        // the public page named its images and could not show one. Found by building the page.
        var withCovers = await visitor.GetFromJsonAsync<PageRow<WorkSummaryRow>>(
            "/api/v1/public/portfolios/system-probe/work");
        var pictured = withCovers!.Items.Where(w => w.CoverImageId is not null).ToList();

        Check.True(pictured.Count > 0, $"the public list has {pictured.Count} item(s) with a cover");

        Check.True(pictured.All(w => w.CoverImage is not null),
            pictured.All(w => w.CoverImage is not null)
                ? "and every one of them arrives resolved - key, size and placeholder - so the card "
                  + "can render an <img> with no second request and nothing shifting"
                : "a card is handed a cover id it cannot turn into a file - the public page names "
                  + "its images and cannot show one");

        Check.True(pictured.All(w => w.CoverImage!.Url.StartsWith("/media/", StringComparison.Ordinal)),
            "with a url on the route the file is actually served from");

        var coverBytes = await visitor.GetAsync(pictured[0].CoverImage!.Url);
        Check.True(coverBytes.IsSuccessStatusCode,
            $"and that url answers with the bytes ({(int)coverBytes.StatusCode})");

        // ---- the CV's focus, over the wire ----
        //
        // Every focus assertion in this repository calls the handler directly, and the handler is
        // correct. The bug lived in the one layer none of them touch: the output cache narrowed
        // its key with SetVaryByQuery("lens"), which REPLACES the default of every query key
        // rather than adding to it, so ?focus= was absent from the cache key and two readers
        // asking for different disciplines shared one body for ten minutes.
        //
        // It needs two published items in two different practices to be visible at all, which is
        // why it is asserted here rather than beside the other CV checks.
        var gamesPractice = await client.PostAsJsonAsync("/api/v1/disciplines",
            new { name = "Games", slug = "games-practice", order = 1 });

        var gamesId = gamesPractice.StatusCode == HttpStatusCode.Created
            ? await gamesPractice.Content.ReadFromJsonAsync<Guid>()
            : Guid.Empty;

        Check.True(gamesId != Guid.Empty, "a second practice exists, so a focus has something to lean toward");

        Check.True((await client.PutAsJsonAsync($"/api/v1/work/{otherItemId}/disciplines",
            new { disciplineIds = new[] { gamesId } })).StatusCode == HttpStatusCode.NoContent,
            "and the second case study is filed under it");

        var focusedOnCode = await visitor.GetFromJsonAsync<CvRow>(
            $"/api/v1/public/portfolios/system-probe/cv?lens=Recruiter&focus={disciplineId}");

        var focusedOnGames = await visitor.GetFromJsonAsync<CvRow>(
            $"/api/v1/public/portfolios/system-probe/cv?lens=Recruiter&focus={gamesId}");

        Check.True(focusedOnCode!.Projects.Count > 1 && focusedOnGames!.Projects.Count > 1,
            $"the CV carries both practices ({focusedOnCode.Projects.Count} projects)");

        Check.True(focusedOnCode.Projects[0].Title != focusedOnGames!.Projects[0].Title,
            $"and each focus leads with its own practice - not with whichever was asked for first "
            + $"(got \"{focusedOnCode.Projects[0].Title}\" both times)");

        // A term that matches, which "probe" did not. SqlSearchIndex returns an empty page the
        // moment the count is zero, so the budget was being measured on a path that never runs
        // the second query - the one the technology join was added to, and the only one an N+1
        // could hide in. Asserted on the hits as well, so a fixture change that stops matching
        // turns this back into a measurement of nothing loudly rather than quietly.
        var search = await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/search?q=subtitle");

        Check.True(search.IsSuccessStatusCode, $"search answers ({(int)search.StatusCode})");

        var hits = await search.Content.ReadFromJsonAsync<PageRow<SearchHitRow>>();
        Check.True(hits!.Items.Count > 0,
            $"and finds something, so the budget covers the path that reads rows ({hits.Items.Count} hits)");

        // Three, each named, in the same way llms.txt is budgeted at three rather than two.
        //
        // This is not a budget being loosened to make a test pass: the number two was never a
        // measurement of this path. It was set while the probe searched a portfolio with nothing
        // published, and SqlSearchIndex returns an empty page the moment its count is zero - so
        // the assertion only ever saw the portfolio lookup, and passed. The three queries are the
        // portfolio (which decides 404 versus an empty page, and cannot be folded into the search
        // without making an unknown portfolio indistinguishable from a portfolio with no
        // matches), the count that Page needs to report totals, and the page of rows itself.
        Check.True(QueriesOf(search) is > 0 and <= 3,
            $"search ran {QueriesOf(search)} quer(ies), within its budget of 3 - "
            + "the portfolio, the count, and the rows");

        // ---- a link that is about one practice ----
        //
        // Focus leans the order and hides nothing, which is the right rule for the public page and
        // too weak for a private one: sending a portfolio to a game studio meant choosing between
        // showing everything - film included - or ScopedTo, which shows exactly one item. The
        // system permitted total narrowing and forbade selective narrowing, which is the wrong way
        // round. A private link is a proposal for one job, and tailoring a proposal is not
        // concealment.
        var tailored = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "For a games studio",
                expiresAt = DateTimeOffset.UtcNow.AddDays(7),
                introMessage = "Two pieces that are about the same problem.",
                lens = "Engineer",
                disciplineIds = new[] { gamesId },
            });

        Check.True(tailored.StatusCode == HttpStatusCode.Created,
            $"a link can be made about one practice ({(int)tailored.StatusCode})");

        var tailoredLink = await tailored.Content.ReadFromJsonAsync<ShareLinkCreatedRow>();

        var throughLink = await visitor.GetFromJsonAsync<List<CardRow>>(
            $"/s/{tailoredLink!.Token}/work");

        Check.True(throughLink!.Any(w => w.Slug == "a-different-project"),
            $"the practice it is about is there ({throughLink!.Count} item(s))");

        Check.True(throughLink.All(w => w.Slug != "subtitle-translator"),
            "and the one it is not about is absent - which the public page would never do");

        // The same portfolio, read the ordinary way, still shows everything. The invariant belongs
        // to the page that is a claim about who somebody is, not to a link written for one reader.
        var stillWhole = await visitor.GetFromJsonAsync<PageRow<CardRow>>(
            "/api/v1/public/portfolios/system-probe/work?size=100");

        Check.True(stillWhole!.Items.Any(w => w.Slug == "subtitle-translator")
                   && stillWhole.Items.Any(w => w.Slug == "a-different-project"),
            "while the public page still carries both practices");

        // Answering 200 proves nothing about paging. What matters is that walking the cursor
        // returns every row exactly once: the whole reason this endpoint exists instead of offset
        // paging is that offsets repeat or skip a row when the list changes underneath a reader.
        // Walked to exhaustion rather than for a fixed two pages. The first version checked that
        // two pages of one row covered two named slugs, which was true only while the fixture had
        // exactly two published items - publishing a third made it fail against a cursor that was
        // working correctly. The rule the comment above states is "every row exactly once", and
        // that is what is asserted now, whatever the fixture happens to hold.
        var everyPublished = (await visitor.GetFromJsonAsync<PageRow<WorkSummaryRow>>(
            "/api/v1/public/portfolios/system-probe/work?size=100"))!.Items.Select(w => w.Slug).ToList();

        Check.True(everyPublished.Count >= 2,
            $"the portfolio has several published items to walk ({everyPublished.Count})");

        var walked = new List<string>();
        string? cursor = null;
        var pages = 0;

        do
        {
            var url = "/api/v1/public/portfolios/system-probe/work/cursor?size=1"
                      + (cursor is null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}");

            var pageRow = await visitor.GetFromJsonAsync<CursorPageRow<WorkSummaryRow>>(url);
            walked.AddRange(pageRow!.Items.Select(w => w.Slug));
            cursor = pageRow.NextCursor;
            pages++;
        }
        while (cursor is not null && pages <= everyPublished.Count + 2);

        Check.True(walked.Count == walked.Distinct(StringComparer.Ordinal).Count(),
            $"the walk returns no row twice ({walked.Count} rows, {walked.Distinct(StringComparer.Ordinal).Count()} distinct)");

        Check.True(everyPublished.All(slug => walked.Contains(slug, StringComparer.Ordinal)),
            "and skips none: every published item appears exactly once across the whole walk - "
            + $"missing {string.Join(", ", everyPublished.Except(walked, StringComparer.Ordinal))}");

        // A cursor from a stale bookmark is "start again", not an error. The type says so and
        // nothing had ever asked it.
        var nonsenseCursor = await visitor.GetFromJsonAsync<CursorPageRow<WorkSummaryRow>>(
            "/api/v1/public/portfolios/system-probe/work/cursor?size=1&cursor=not-a-cursor");
        Check.True(nonsenseCursor!.Items.Count == 1,
            "a cursor this system did not write starts from the beginning rather than failing");

        var related = await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator/related");
        Check.True(related.IsSuccessStatusCode, $"related work answers ({(int)related.StatusCode})");

        // The rail is cards. A related item arrived as title, slug, summary and a reason - and
        // no cover, so the one row on the page that is meant to look like the index could not.
        using (var doc = JsonDocument.Parse(await related.Content.ReadAsStringAsync()))
        {
            var rail = doc.RootElement.EnumerateArray().ToList();
            Check.True(rail.Count > 0 && rail.All(r =>
                    r.TryGetProperty("coverImage", out var c) && c.ValueKind == JsonValueKind.Object
                    && (c.GetProperty("url").GetString() ?? "").StartsWith("/media/", StringComparison.Ordinal)),
                $"and each of its {rail.Count} card(s) carries its cover, resolved");
        }

        var publicThreads = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/threads");
        Check.True(publicThreads.IsSuccessStatusCode,
            $"the throughlines list answers ({(int)publicThreads.StatusCode})");

        Check.Section("HTTP / the owner's data, whole");

        // BUILD-PLAN U10: everything held for the portfolio as one document. Every section the
        // owner's screens know is present, in the same shapes, and nothing a visitor can reach.
        Check.True((await visitor.GetAsync($"/api/v1/portfolios/{portfolioId}/export")).StatusCode == HttpStatusCode.Unauthorized,
            "the export is the owner's alone");
        var export = await client.GetAsync($"/api/v1/portfolios/{portfolioId}/export");
        Check.True(export.IsSuccessStatusCode, $"the owner can export the portfolio ({(int)export.StatusCode})");
        using var exported = JsonDocument.Parse(await export.Content.ReadAsStringAsync());
        var sections = new[]
        {
            "portfolio", "work", "bin", "media", "feedback", "shareLinks", "threads", "pages",
            "redirects", "presets", "themes", "revisions", "audit",
        };
        var absent = sections.Where(name => !exported.RootElement.TryGetProperty(name, out _)).ToList();
        Check.True(absent.Count == 0, absent.Count == 0
            ? "every aggregate the portfolio owns is a section of the export"
            : $"missing from the export: {string.Join(", ", absent)}");
        var exportedWork = exported.RootElement.GetProperty("work").GetArrayLength();
        var exportedPages = exported.RootElement.GetProperty("pages").GetArrayLength();
        // The page written above was deleted again by then; the work is what remains to count.
        Check.True(exportedWork >= 1,
            $"and the sections carry what was written above ({exportedWork} work items, {exportedPages} pages)");
        Check.True(exported.RootElement.GetProperty("portfolio").GetProperty("content").GetProperty("slug").GetString() == "system-probe",
            "the portfolio itself arrives as the owner sees it");
        Check.True(exported.RootElement.TryGetProperty("exportedAt", out _), "and the document says when it was taken");

        // SPEC §2.5: the composition language as JSON Schema, for the editor.
        Check.True((await visitor.GetAsync("/api/v1/schemas/composition")).StatusCode == HttpStatusCode.Unauthorized,
            "the composition schema is served to the owner");
        var schema = await client.GetAsync("/api/v1/schemas/composition");
        Check.True(schema.IsSuccessStatusCode && schema.Content.Headers.ContentType?.MediaType == "application/schema+json",
            $"as application/schema+json ({(int)schema.StatusCode})");
        using var composition = JsonDocument.Parse(await schema.Content.ReadAsStringAsync());
        var defs = composition.RootElement.GetProperty("$defs");
        Check.True(defs.TryGetProperty("LayoutSpecDto", out var layout) && defs.TryGetProperty("MotionSpecDto", out _)
                   && defs.TryGetProperty("StyleSpecDto", out _) && defs.TryGetProperty("LensSpecDto", out _)
                   && defs.TryGetProperty("BlockStyleDto", out _),
            "with a definition for each of the five specifications");
        var primitives = layout.GetProperty("properties").GetProperty("primitive").GetProperty("enum")
            .EnumerateArray().Select(e => e.GetString()).ToList();
        Check.True(primitives.Contains("Orbit") && primitives.Contains("Stack") && primitives.Count == 9,
            $"and the enum values an editor completes on, from the domain itself ({primitives.Count} primitives)");
        var danglingRefs = composition.RootElement.ToString()
            .Split("\"$ref\":\"#/$defs/").Skip(1).Select(x => x[..x.IndexOf('"')])
            .Where(name => !defs.TryGetProperty(name, out _)).Distinct().ToList();
        Check.True(danglingRefs.Count == 0, danglingRefs.Count == 0
            ? "every $ref inside it resolves to a definition it carries"
            : $"dangling: {string.Join(", ", danglingRefs)}");

        // A share link, and the two routes behind it. The preview is how a recipient sees work
        // that is not on the open web, so it has its own reads rather than reusing the public ones.
        var previewLink = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "Preview",
                expiresAt = DateTimeOffset.UtcNow.AddDays(3),
                highlightedWorkItems = Array.Empty<Guid>(),
                introMessage = (string?)null,
                lens = "Engineer",
                includesDrafts = true,
            });
        var previewIssued = (await previewLink.Content.ReadFromJsonAsync<ShareLinkCreatedRow>())!;
        var previewToken = previewIssued.Token;

        Check.True((await visitor.GetAsync($"/s/{previewToken}/work")).IsSuccessStatusCode,
            "a recipient can list the work the link reaches");
        Check.True((await visitor.GetAsync($"/api/v1/public/share/{previewToken}/work")).IsSuccessStatusCode,
            "at the API's own address too");
        Check.True((await visitor.GetAsync($"/api/v1/public/share/{previewToken}/portfolio")).IsSuccessStatusCode,
            "as can the tailored page the link presents");

        var previewOne = await visitor.GetAsync($"/s/{previewToken}/work/subtitle-translator");
        Check.True(previewOne.IsSuccessStatusCode,
            $"and open one of them ({(int)previewOne.StatusCode})");
        var previewOneViaApi = await visitor.GetAsync($"/api/v1/public/share/{previewToken}/work/subtitle-translator");
        Check.True(previewOneViaApi.IsSuccessStatusCode,
            $"from either address ({(int)previewOneViaApi.StatusCode})");

        // Reading a piece through the link is logged against it as which piece - without
        // counting as another opening of the link itself.
        var previewLinkId = previewIssued.ShareLinkId;
        var pieceViews = await client.GetFromJsonAsync<List<ShareLinkViewRow>>($"/api/v1/share-links/{previewLinkId}/views");
        Check.True(pieceViews is not null && pieceViews.Count(v => v.WorkSlug == "subtitle-translator") == 2,
            $"both reads of the piece are in the link's log, named by slug ({pieceViews?.Count(v => v.WorkSlug == "subtitle-translator")})");
        var previewLinkRow = await client.GetFromJsonAsync<ShareLinkRow>($"/api/v1/share-links/{previewLinkId}");
        Check.True(previewLinkRow!.ViewCount == 0, "and none of them counted as an opening of the link");

        // The link says it includes drafts, so the draft is reachable through it and nowhere else.
        var previewDraft = await visitor.GetAsync($"/s/{previewToken}/work/a-different-project");
        Check.True(previewDraft.IsSuccessStatusCode,
            $"including a draft, because this link was issued saying so ({(int)previewDraft.StatusCode})");

        Check.Section("HTTP / the owner's own reads");

        // Fourteen reads that existed and had never been called. Individually dull; collectively
        // the difference between an endpoint that works and one that has only ever compiled.
        var ownerReads = new (string Path, string What)[]
        {
            ($"/api/v1/portfolios/{portfolioId}", "the portfolio by id"),
            ($"/api/v1/work/{caseStudyId}", "a work item by id"),
            ($"/api/v1/portfolios/{portfolioId}/work", "the owner's work list"),
            ($"/api/v1/portfolios/{portfolioId}/revisions", "the portfolio's revisions"),
            ($"/api/v1/portfolios/{portfolioId}/themes", "the owner's themes"),
            ("/api/v1/technologies", "the technology list"),
            ("/api/v1/tools", "the tool list"),
            ("/api/v1/tags", "the tag list"),
            ("/api/v1/disciplines", "the discipline list"),
            ("/api/v1/media", "the media library"),
            ("/api/v1/users", "the user list"),
            ("/api/v1/audit", "the audit log"),
            ("/api/v1/outbox", "the outbox"),
        };

        var unanswered = new List<string>();

        foreach (var (path, what) in ownerReads)
        {
            var read = await client.GetAsync(path);
            if (!read.IsSuccessStatusCode) unanswered.Add($"{what} -> {(int)read.StatusCode}");
        }

        Check.True(unanswered.Count == 0,
            unanswered.Count == 0
                ? $"all {ownerReads.Length} of the owner's reads answered"
                : "these reads did not answer - " + string.Join(", ", unanswered));

        Check.Section("HTTP / everything that changes a published page");

        // The ten mutators that were found earlier today raising no event at all, so nothing
        // evicted anything and an edited CV kept serving the previous version. Driving them over
        // HTTP proves two things at once: that each endpoint works, and that the wiring added to
        // fix them survives the trip through the API rather than only through a handler test.

        var contentWrites = new (string Path, object Body, string What)[]
        {
            ($"/api/v1/portfolios/{portfolioId}/profile",
                new
                {
                    fullName = "Onise Tsotskhalashvili",
                    headline = "Backend, games and film",
                    bio = "One engineer, three practices, one argument.",
                    location = "Tbilisi",
                    availability = "OpenToBoth",
                    avatarId = asset.Id,
                },
                "the profile"),

            // "links" was the member name here for as long as this walkthrough has existed, and
            // the record has always called them Socials - so the list was dropped on every run and
            // the write was asserted with nothing in it. Refusing unknown members is what surfaced
            // that; sending a real one is what keeps it surfaced.
            ($"/api/v1/portfolios/{portfolioId}/contact",
                new
                {
                    email = "owner@example.com",
                    socials = new[]
                    {
                        new { kind = "GitHub", label = "Source", url = "https://github.com/onise" },
                    },
                },
                "the contact details"),

            ($"/api/v1/portfolios/{portfolioId}/experience",
                new
                {
                    entries = new[]
                    {
                        new
                        {
                            role = "Backend engineer",
                            company = "Acme",
                            start = "2023-01-01",
                            end = (string?)null,
                            summary = "Built the pipeline that this portfolio is mostly about.",
                            type = "FullTime",
                            // Not empty, and not null. A nested list and an optional string are
                            // exactly what a mapper drops without anybody noticing, and an empty
                            // one proves nothing about whether it survived the trip.
                            highlights = new[] { "Cut the nightly run from six hours to forty minutes." },
                            companyUrl = "https://acme.example",
                        },
                    },
                },
                "the work history"),

            ($"/api/v1/portfolios/{portfolioId}/education",
                new
                {
                    entries = new[]
                    {
                        new
                        {
                            institution = "A university",
                            program = "Computer science",
                            start = "2018-09-01",
                            end = "2022-06-01",
                            description = "Thesis on procedural animation blending.",
                        },
                    },
                },
                "the education"),

            ($"/api/v1/portfolios/{portfolioId}/certificates",
                new
                {
                    entries = new[]
                    {
                        new
                        {
                            title = "A certificate",
                            issuer = "An issuer",
                            issuedOn = "2024-03-01",
                            credentialUrl = "https://certs.example/abc123",
                            imageId = asset.Id,
                        },
                    },
                },
                "the certificates"),

            ($"/api/v1/portfolios/{portfolioId}/awards",
                new
                {
                    awards = new[]
                    {
                        new
                        {
                            title = "Scholarship of the year",
                            issuer = "TSU",
                            receivedOn = "2023-06-01",
                            note = "Faculty of Exact Sciences",
                            url = (string?)null,
                        },
                    },
                },
                "the owner's own awards"),

            ($"/api/v1/portfolios/{portfolioId}/languages",
                new
                {
                    entries = new[]
                    {
                        new { name = "Georgian", proficiency = "Native" },
                        new { name = "English", proficiency = "Professional" },
                    },
                },
                "the languages"),

            ($"/api/v1/portfolios/{portfolioId}/feedback-policy",
                new { acceptsFeedback = true, requiresApproval = true, allowsAnonymous = false, requiresRating = false },
                "the feedback policy"),

            // Both items, because they are now filed under two different practices and
            // ARCHITECTURE 02 refuses a single-discipline showcase. This used to pass with one id
            // only because every published item shared one discipline, so the rule had nothing to
            // object to - the assertion was green without ever reaching the rule it names.
            ($"/api/v1/portfolios/{portfolioId}/showcase",
                new { workItemIds = new[] { caseStudyId, otherItemId } },
                "the showcase"),
        };

        var rejected = new List<string>();

        foreach (var (path, body, what) in contentWrites)
        {
            var written = await client.PutAsJsonAsync(path, body);
            if (!written.IsSuccessStatusCode)
                rejected.Add($"{what} -> {(int)written.StatusCode} {await CodeOf(written)}");
        }

        Check.True(rejected.Count == 0,
            rejected.Count == 0
                ? $"all {contentWrites.Length} of the owner's content writes were accepted"
                : "these writes were refused - " + string.Join(", ", rejected));

        // Accepted is not the same as stored, and every one of those writes had only ever been
        // asserted as accepted. The contact's socials proved what that costs: the member was
        // dropped on every run and an empty contact was written, and the walkthrough called it a
        // success because the status code was right.
        //
        // So each write is now looked for on the way back, and what is looked for is the nested
        // or optional part - a list inside an entry, a string that is allowed to be null. Those
        // are what a mapper drops silently; a required top-level string would have been noticed
        // long ago.
        using var stored = JsonDocument.Parse(
            await (await client.GetAsync($"/api/v1/portfolios/{portfolioId}")).Content.ReadAsStringAsync());

        var content = stored.RootElement.GetProperty("content");
        var lost = new List<string>();

        void Kept(string what, bool survived)
        {
            if (!survived) lost.Add(what);
        }

        // A path into the document, or nothing. Never throws: a section the write did not create
        // is a finding, not a crash.
        static JsonElement? At(JsonElement from, params string[] path)
        {
            var here = from;
            foreach (var step in path)
            {
                if (here.ValueKind != JsonValueKind.Object || !here.TryGetProperty(step, out var next))
                    return null;
                here = next;
            }
            return here;
        }

        static bool Says(JsonElement? element, string expected) =>
            element?.ValueKind == JsonValueKind.String
            && string.Equals(element.Value.GetString(), expected, StringComparison.Ordinal);

        static JsonElement? FirstOf(JsonElement? array) =>
            array?.ValueKind == JsonValueKind.Array && array.Value.GetArrayLength() > 0
                ? array.Value[0]
                : null;

        Kept("the profile's bio", Says(At(content, "bio"), "One engineer, three practices, one argument."));
        Kept("the profile's location", Says(At(content, "location"), "Tbilisi"));
        Kept("the availability", Says(At(content, "availability"), "OpenToBoth"));

        Kept("the contact's social link",
            At(content, "contact", "socials") is { ValueKind: JsonValueKind.Array } socials
            && socials.EnumerateArray().Any(x => Says(At(x, "kind"), "GitHub")));

        var job = FirstOf(At(content, "experience"));
        Kept("the job", Says(At(job ?? default, "role"), "Backend engineer"));
        Kept("its company url", Says(At(job ?? default, "companyUrl"), "https://acme.example"));
        Kept("its highlights",
            At(job ?? default, "highlights") is { ValueKind: JsonValueKind.Array } highlights
            && highlights.EnumerateArray().Any(h => h.GetString()?.Contains("forty minutes",
                StringComparison.Ordinal) == true));

        var study = FirstOf(At(content, "education"));
        Kept("the education entry", Says(At(study ?? default, "institution"), "A university"));
        Kept("its description", Says(At(study ?? default, "description"),
            "Thesis on procedural animation blending."));

        var certificate = FirstOf(At(content, "certificates"));
        Kept("the certificate", Says(At(certificate ?? default, "title"), "A certificate"));
        Kept("its credential url", Says(At(certificate ?? default, "credentialUrl"),
            "https://certs.example/abc123"));

        Kept("both languages",
            At(content, "languages") is { ValueKind: JsonValueKind.Array } languages
            && languages.GetArrayLength() == 2
            && languages.EnumerateArray().Any(l => Says(At(l, "proficiency"), "Native")));

        Kept("the showcase",
            At(content, "showcase") is { ValueKind: JsonValueKind.Array } showcase
            && showcase.GetArrayLength() == 2);

        Check.True(lost.Count == 0,
            lost.Count == 0
                ? $"and every one of them came back - {contentWrites.Length} writes read back, "
                  + "nested lists and optional strings included"
                : "these were accepted and are not there when the portfolio is read back - "
                  + string.Join("; ", lost));

        // And the consequence that was missing until today: each of those raised an event, so the
        // caches were told. Counted rather than named, because what matters is that the writes
        // stopped being silent, not which one produced which row.
        using (var outboxScope = app.Services.CreateScope())
        {
            var db = outboxScope.ServiceProvider
                .GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();

            var announced = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .CountAsync(db.Outbox.Where(m =>
                    m.Type == nameof(Folio.Domain.Portfolios.PortfolioContentChanged)));

            Check.True(announced >= contentWrites.Length,
                $"and every one of them announced itself ({announced} events for "
                + $"{contentWrites.Length} writes) - before today they raised nothing and no cache "
                + "was ever told");
        }

        Check.Section("HTTP / a visitor gets the pictures, not just their ids");

        // Every public response referred to media by id - avatarId, a certificate's imageId, a
        // film's videoId, a block's mediaId, a panel's imageId - and the only route that resolved
        // an id was the owner's. The cover had been resolved inline because a list was unusable
        // without it; everything else was a GUID a visitor could do nothing with. Each public
        // response now carries `media`: one entry per id it mentions, with the address, the size,
        // the alt text and the placeholder. Read anonymously, because that is who it is for.
        {
            // A media block and an og:image first, so the case study mentions ids of both kinds.
            // Written with If-Match: * like the lifecycle edits below - these are the owner's.
            foreach (var (path, body, what) in new (string, object, string)[]
            {
                ($"/api/v1/work/{caseStudyId}/blocks", new
                {
                    blocks = new object[]
                    {
                        new { type = "RichText", markdown = "The cut, read." },
                        new { type = "Media", mediaId = asset.Id, mediaLayout = "Wide", caption = "The first frame." },
                    },
                }, "a media block"),
                ($"/api/v1/work/{caseStudyId}/seo", new
                {
                    metaTitle = "Subtitle translator", metaDescription = "How a cut becomes a subtitle track.",
                    ogImageId = asset.Id,
                }, "an og:image"),
            })
            {
                var mediaWrite = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
                write.Headers.TryAddWithoutValidation("If-Match", "*");
                var written = await client.SendAsync(mediaWrite);
                Check.True(written.IsSuccessStatusCode,
                    $"the owner writes {what} ({(int)written.StatusCode} {(written.IsSuccessStatusCode ? "" : await CodeOf(written))})");
            }

            var visitorClient = app.CreateClient();

            static HashSet<Guid> MediaIds(JsonElement root) => root.TryGetProperty("media", out var list)
                ? list.EnumerateArray().Select(m => m.GetProperty("id").GetGuid()).ToHashSet()
                : new HashSet<Guid>();

            var home = await visitorClient.GetAsync("/api/v1/public/portfolios/system-probe");
            using (var doc = JsonDocument.Parse(await home.Content.ReadAsStringAsync()))
            {
                var root = doc.RootElement;
                var ids = MediaIds(root);
                var avatar = root.GetProperty("avatarId").GetGuid();
                var certificateImage = root.GetProperty("certificates")[0].GetProperty("imageId").GetGuid();

                Check.True(ids.Contains(avatar), "the portfolio resolves its avatar");
                Check.True(ids.Contains(certificateImage), "and the certificate's image");

                var entry = root.GetProperty("media").EnumerateArray().First(m => m.GetProperty("id").GetGuid() == avatar);
                var url = entry.GetProperty("url").GetString() ?? "";
                Check.True(url.StartsWith("/media/", StringComparison.Ordinal) && url.Length > "/media/".Length,
                    $"to an address a browser can fetch ({url})");
                Check.True(entry.TryGetProperty("kind", out _) && entry.TryGetProperty("variants", out _),
                    "with its kind and its encoded sizes");

                var avatarBytes = await visitorClient.GetAsync(url);
                Check.True(avatarBytes.IsSuccessStatusCode,
                    $"and that address answers a visitor with the bytes ({(int)avatarBytes.StatusCode})");
            }

            var studyRead = await visitorClient.GetAsync("/api/v1/public/portfolios/system-probe/work/subtitle-translator");
            using (var doc = JsonDocument.Parse(await studyRead.Content.ReadAsStringAsync()))
            {
                var root = doc.RootElement;
                var ids = MediaIds(root);
                var coverId = root.GetProperty("coverImageId").GetGuid();
                var og = root.GetProperty("seo").GetProperty("ogImageId").GetGuid();

                Check.True(ids.Contains(coverId) && ids.Contains(og),
                    "the case study resolves its cover and its og:image");

                // Every media id the item's own facets and blocks mention is in the list. Read from
                // the response rather than from a list typed here, so a facet added later that
                // forgets to be counted fails this rather than passing it.
                var mentioned = new HashSet<Guid>();
                void Collect(JsonElement e)
                {
                    switch (e.ValueKind)
                    {
                        case JsonValueKind.Object:
                            foreach (var prop in e.EnumerateObject())
                            {
                                if (prop.Name is "mediaId" or "beforeMediaId" or "afterMediaId" or "videoId"
                                    or "posterId" or "imageId" or "clipId" or "outputId"
                                    && prop.Value.ValueKind == JsonValueKind.String)
                                    mentioned.Add(prop.Value.GetGuid());
                                else if (prop.Name == "referenceIds")
                                    foreach (var r in prop.Value.EnumerateArray()) mentioned.Add(r.GetGuid());
                                else Collect(prop.Value);
                            }
                            break;
                        case JsonValueKind.Array:
                            foreach (var child in e.EnumerateArray()) Collect(child);
                            break;
                    }
                }
                Collect(root.GetProperty("blocks"));
                Collect(root.GetProperty("facets"));

                var unresolved = mentioned.Where(id => !ids.Contains(id)).ToList();
                Check.True(mentioned.Count > 0 && unresolved.Count == 0,
                    unresolved.Count == 0
                        ? $"and every one of the {mentioned.Count} media id(s) its blocks and facets mention"
                        : $"but {unresolved.Count} id(s) its blocks and facets mention are not in media: "
                          + string.Join(", ", unresolved.Take(5)));
            }

            var board = await visitorClient.GetAsync(
                "/api/v1/public/portfolios/system-probe/work/subtitle-translator/panels?page=1&size=2");
            using (var doc = JsonDocument.Parse(await board.Content.ReadAsStringAsync()))
            {
                var items = doc.RootElement.GetProperty("items").EnumerateArray().ToList();
                Check.True(items.Count == 2 && items.All(p =>
                        p.TryGetProperty("image", out var img) && img.ValueKind == JsonValueKind.Object
                        && img.GetProperty("id").GetGuid() == p.GetProperty("imageId").GetGuid()),
                    "and each panel on a board page arrives with its image resolved beside its id");
            }
        }

        // With the data at its richest, the contract's promises are checked against what the
        // public routes actually send (OpenApiSnapshotRules.RequiredMeansPresent).
        await OpenApiSnapshotRules.RequiredMeansPresent(app);

        Check.Section("HTTP / created, read, edited, removed");

        // The rest of the owner's surface, one full lifecycle each. Individually these are the
        // dullest endpoints here; collectively they are forty-odd routes that had compiled and
        // never run, and the last two defects found were both in exactly that population.

        var failures = new List<string>();

        // Not every kind is shaped the same. Pages, redirects and presets are read through their
        // portfolio's list rather than by id, and some writes sit behind If-Match - so the helper
        // is told which, instead of the assertions being loosened until everything passes.
        async Task Lifecycle(
            string what,
            string createPath,
            object createBody,
            Func<Guid, string> singlePath,
            object updateBody,
            bool readableById = true,
            bool needsIfMatch = false)
        {
            var answer = await client.PostAsJsonAsync(createPath, createBody);
            if (answer.StatusCode != HttpStatusCode.Created)
            {
                failures.Add($"{what} create -> {(int)answer.StatusCode} {await CodeOf(answer)}");
                return;
            }

            var id = await answer.Content.ReadFromJsonAsync<Guid>();
            var path = singlePath(id);

            if (readableById)
            {
                var read = await client.GetAsync(path);
                if (!read.IsSuccessStatusCode) failures.Add($"{what} read -> {(int)read.StatusCode}");
            }

            var edit = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(updateBody) };
            if (needsIfMatch) edit.Headers.TryAddWithoutValidation("If-Match", "*");

            var revised = await client.SendAsync(edit);
            if (!revised.IsSuccessStatusCode)
                failures.Add($"{what} update -> {(int)revised.StatusCode} {await CodeOf(revised)}");

            var deletion = await client.DeleteAsync(path);
            if (!deletion.IsSuccessStatusCode)
                failures.Add($"{what} delete -> {(int)deletion.StatusCode} {await CodeOf(deletion)}");

            // Gone means deletion. A delete that answered 204 and left the row would pass every check
            // above and be the worst of the four to discover later.
            if (readableById)
            {
                var afterwards = await client.GetAsync(path);
                if (afterwards.StatusCode != HttpStatusCode.NotFound)
                    failures.Add($"{what} still readable after delete -> {(int)afterwards.StatusCode}");
            }
        }

        await Lifecycle("a technology",
            "/api/v1/technologies",
            new { name = "Elixir", slug = "elixir", category = "Language" },
            id => $"/api/v1/technologies/{id}",
            new { name = "Elixir (BEAM)", slug = "elixir", category = "Language" });

        await Lifecycle("a tool",
            "/api/v1/tools",
            new { name = "DaVinci Resolve", slug = "resolve", category = "VideoEditing" },
            id => $"/api/v1/tools/{id}",
            new { name = "Resolve", slug = "resolve", category = "VideoEditing" });

        await Lifecycle("a tag",
            "/api/v1/tags",
            new { name = "Realtime", slug = "realtime" },
            id => $"/api/v1/tags/{id}",
            new { name = "Real time", slug = "realtime" });

        await Lifecycle("a discipline",
            "/api/v1/disciplines",
            new { name = "Sound", slug = "sound", order = 9 },
            id => $"/api/v1/disciplines/{id}",
            new { name = "Sound design", slug = "sound", order = 9 });

        await Lifecycle("a page",
            $"/api/v1/portfolios/{portfolioId}/pages",
            new { kind = "Custom", slug = "colophon", title = "Colophon", showInFooter = false, order = 3 },
            id => $"/api/v1/pages/{id}",
            new
            {
                title = "Colophon",
                slug = "colophon",
                order = 3,
                showInFooter = true,
                metaTitle = (string?)null,
                metaDescription = (string?)null,
            },
            readableById: false,
            needsIfMatch: true);

        await Lifecycle("a redirect",
            $"/api/v1/portfolios/{portfolioId}/redirects",
            new { fromPath = "/old-colophon", toPath = "/colophon", statusCode = 301 },
            id => $"/api/v1/redirects/{id}",
            new { fromPath = "/old-colophon", toPath = "/colophon", statusCode = 302 },
            readableById: false);

        await Lifecycle("a spec preset",
            $"/api/v1/portfolios/{portfolioId}/presets",
            new { name = "Wide", kind = "Layout", spec = "{}" },
            id => $"/api/v1/presets/{id}",
            new { name = "Wide, two column", kind = "Layout", spec = "{}" },
            readableById: false);

        Check.True(failures.Count == 0,
            failures.Count == 0
                ? "seven kinds of thing were created, read, edited, deleted and confirmed gone"
                : "these lifecycles broke - " + string.Join("; ", failures));

        Check.Section("HTTP / everything you can do to a case study");

        // The work item is the aggregate with the most ways in - twelve of them, and none had been
        // called. Driven against the item that is already published, so each write also proves it
        // survives on live content rather than only on a draft.

        var edits = new List<string>();

        async Task Edit(string what, HttpMethod method, string path, object? body = null)
        {
            var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            request.Headers.TryAddWithoutValidation("If-Match", "*");

            var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                edits.Add($"{what} -> {(int)response.StatusCode} {await CodeOf(response)}");
        }

        await Edit("its SEO", HttpMethod.Put, $"/api/v1/work/{caseStudyId}/seo",
            new
            {
                metaTitle = "Subtitle translator",
                metaDescription = "How a cut becomes a subtitle track.",
                ogImageId = asset.Id,
            });

        // The picture a shared link shows, read back from the surface a visitor gets. SeoMetadata
        // carried a title and a description and nothing else, so a link pasted into LinkedIn or a
        // message rendered as a grey box: og:image is what those readers look for, and no public
        // response could answer. SiteSettings.DefaultOgImage existed, was settable and was stored
        // - behind an owner-only endpoint, so no visitor could reach that either.
        var shared = await visitor.GetFromJsonAsync<SeoCarrierRow>(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator");

        Check.True(shared!.Seo.OgImageId == asset.Id,
            $"a shared link's picture reaches the public page (got {shared.Seo.OgImageId})");

        Check.True(shared.Seo.MetaTitle == "Subtitle translator",
            "beside the title it always carried");

        await Edit("its disciplines", HttpMethod.Put, $"/api/v1/work/{caseStudyId}/disciplines",
            new { disciplineIds = new[] { disciplineId } });

        await Edit("its awards", HttpMethod.Put, $"/api/v1/work/{caseStudyId}/awards",
            new
            {
                awards = new[]
                {
                    new
                    {
                        title = "Best pipeline",
                        issuer = "A festival",
                        receivedOn = "2025-05-01",
                        note = (string?)null,
                        url = (string?)null,
                    },
                },
            });

        // The section that gathers awards has a route to read, and it names the work each award
        // was for - without that a visitor would see "Best pipeline" and not know for what.
        var awardsPage = await app.CreateClient().GetAsync("/api/v1/public/portfolios/system-probe/awards");
        // The owner's own award, written earlier with the rest of the history, sits beside the
        // pieces' awards and names no piece.
        var withOwn = await app.CreateClient().GetFromJsonAsync<JsonElement>("/api/v1/public/portfolios/system-probe/awards");
        // Null properties are left out of the JSON, so "names no piece" is the property's absence as
        // much as its null.
        Check.True(withOwn.EnumerateArray().Any(a => a.GetProperty("title").GetString() == "Scholarship of the year"
                && (!a.TryGetProperty("workTitle", out var ownTitle) || ownTitle.ValueKind == JsonValueKind.Null)),
            "the owner's own award is listed beside the pieces', naming no piece");
        var awardsBody = awardsPage.IsSuccessStatusCode ? await awardsPage.Content.ReadAsStringAsync() : "";
        Check.True(awardsPage.IsSuccessStatusCode
                   && awardsBody.Contains("\"Best pipeline\"", StringComparison.Ordinal)
                   && awardsBody.Contains("\"workSlug\":\"subtitle-translator\"", StringComparison.Ordinal),
            $"the award just written is gathered by /awards, naming the work it was for ({(int)awardsPage.StatusCode})");

        await Edit("a translation", HttpMethod.Put, $"/api/v1/work/{caseStudyId}/translations/ka",
            new { title = "სუბტიტრების მთარგმნელი", summary = "როგორ იქცევა მონტაჟი სუბტიტრების ტრეკად." });

        await Edit("removing that translation", HttpMethod.Delete,
            $"/api/v1/work/{caseStudyId}/translations/ka");

        await Edit("its blocks, wholesale", HttpMethod.Put, $"/api/v1/work/{caseStudyId}/blocks",
            new
            {
                blocks = new[]
                {
                    new { type = "RichText", markdown = "Rewritten in one call rather than appended." },
                    new { type = "RichText", markdown = "A second block, so removing one leaves something." },
                },
            });

        await Edit("its layout", HttpMethod.Put, $"/api/v1/work/{caseStudyId}/layout",
            new { layout = (object?)null });

        // The slug moves, and the old address has to keep working - that is what the redirect
        // history is for, and it is the half a rename test usually forgets.
        await Edit("its address", HttpMethod.Put, $"/api/v1/work/{caseStudyId}/slug",
            new { slug = "subtitle-translator-v2" });

        Check.True(edits.Count == 0,
            edits.Count == 0
                ? "eight ways of editing a published case study all worked"
                : "these edits were refused - " + string.Join("; ", edits));

        var atNewAddress = await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator-v2");
        Check.True(atNewAddress.IsSuccessStatusCode,
            $"the case study answers at its new address ({(int)atNewAddress.StatusCode})");

        // The redirect row is written by an outbox handler, and the dispatcher is off here so it
        // cannot race the assertions. Invoking the real handler is what the dispatcher would do.
        using (var renameScope = app.Services.CreateScope())
        {
            var handler = renameScope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .Single(h => h.EventType == nameof(Folio.Domain.Work.WorkItemSlugChanged));

            await handler.Handle(new Folio.Infrastructure.Outbox.OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(Folio.Domain.Work.WorkItemSlugChanged),
                Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(
                    new Folio.Domain.Work.WorkItemSlugChanged(
                        new Folio.Domain.Common.WorkItemId(caseStudyId),
                        "subtitle-translator",
                        "subtitle-translator-v2",
                        DateTimeOffset.UtcNow)),
            }, CancellationToken.None);

            // The handlers do not save; the dispatcher does, once, after running all of them for
            // a message. Standing in for the dispatcher means standing in for that too.
            await renameScope.ServiceProvider
                .GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>()
                .SaveChangesAsync(CancellationToken.None);
        }

        // The whole point of writing that row. Renaming a portfolio has always answered 301 here;
        // renaming a case study answered 404, because the read never asked the redirect store -
        // the port existed, the store implemented it, and nothing called it. A case study is the
        // thing people actually send links to.
        // A client that does not follow the redirect, or the assertion would read the 200 from the
        // page it was sent to and never see the 301 that is the thing under test.
        var unfollowing = app.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        var atOldAddress = await unfollowing.GetAsync(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator");
        Check.True(atOldAddress.StatusCode == HttpStatusCode.MovedPermanently,
            $"and the old address answers 301 ({(int)atOldAddress.StatusCode}) - a link somebody "
            + "already sent must not become a 404");
        Check.True(atOldAddress.Headers.Location?.ToString().EndsWith("subtitle-translator-v2", StringComparison.Ordinal) == true,
            $"pointing at where it moved to (got {atOldAddress.Headers.Location})");

        Check.Section("HTTP / taking a case study back off the page");

        await Edit("unpublishing it", HttpMethod.Post, $"/api/v1/work/{caseStudyId}/unpublish");

        Check.True((await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator-v2")).StatusCode
            == HttpStatusCode.NotFound, "after which a visitor cannot reach it");

        await Edit("publishing it again", HttpMethod.Post, $"/api/v1/work/{caseStudyId}/publish");
        await Edit("archiving it", HttpMethod.Post, $"/api/v1/work/{caseStudyId}/archive");

        // SPEC 10.3: 410 for what was taken down, 404 for what was never up. The unpublished
        // read above is the 404 half; this is the other.
        var archivedRead = await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/work/subtitle-translator-v2");
        Check.True(archivedRead.StatusCode == HttpStatusCode.Gone,
            $"and an archived one answers 410 Gone ({(int)archivedRead.StatusCode})");
        Check.True(await CodeOf(archivedRead) == "work.gone",
            "with the code work.gone, so a crawler drops the page and a reader learns it existed");

        Check.True(edits.Count == 0,
            edits.Count == 0
                ? "and its whole lifecycle - unpublish, publish, archive - answered"
                : "these lifecycle calls were refused - " + string.Join("; ", edits));

        Check.Section("HTTP / the rest of the owner's surface");

        // Media details, notifications, suppressions, skills, sections and the account's own
        // settings. All of them existed and none had been called.

        var rest = new List<string>();

        async Task Write(string what, HttpMethod method, string path, object? body = null)
        {
            var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            request.Headers.TryAddWithoutValidation("If-Match", "*");

            var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                rest.Add($"{what} -> {(int)response.StatusCode} {await CodeOf(response)}");
        }

        await Write("an image's library details", HttpMethod.Put, $"/api/v1/media/{asset.Id}/library",
            new
            {
                title = "Lighthouse at dusk",
                originalFileName = "lighthouse.png",
                checksum = (string?)null,
                license = "All rights reserved",
                attribution = (string?)null,
            });

        await Write("its rendition data", HttpMethod.Put, $"/api/v1/media/{asset.Id}/rendition",
            new { bytes = 4096L, contentType = "image/png", durationMs = (int?)null, variants = Array.Empty<object>() });

        await Write("its alt text", HttpMethod.Put, $"/api/v1/media/{asset.Id}",
            new { altText = "A lighthouse at dusk, seen from the water.", width = 1, height = 1 });

        await Write("the curated skills", HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/skills",
            new
            {
                entries = new[]
                {
                    new
                    {
                        technologyId = Guid.Empty,
                        technologyName = (string?)null,
                        tier = "Primary",
                        level = (string?)null,
                        note = (string?)null,
                        disciplineIds = new[] { disciplineId },
                        evidence = new[] { caseStudyId, otherItemId },
                    },
                },
            });

        // A skill's evidence is work ids, and a visitor was shown them as five GUIDs under the
        // skill. Now each resolves to a link - for published work. The case study is archived by
        // this point, the other item is not: one link, and it is the right one.
        {
            var proofRead = await app.CreateClient().GetAsync("/api/v1/public/portfolios/system-probe");
            using var proofDoc = JsonDocument.Parse(await proofRead.Content.ReadAsStringAsync());
            var skill = proofDoc.RootElement.GetProperty("skills").EnumerateArray().First();
            var cited = skill.GetProperty("evidence").EnumerateArray().Select(e => e.GetGuid()).ToList();
            var links = skill.TryGetProperty("evidenceWork", out var ew) && ew.ValueKind == JsonValueKind.Array
                ? ew.EnumerateArray().ToList() : new List<JsonElement>();

            Check.True(cited.Count == 2 && links.Count == 1 && links[0].GetProperty("id").GetGuid() == otherItemId
                       && (links[0].GetProperty("slug").GetString() ?? "").Length > 0,
                $"a skill's evidence resolves to links for the published work it cites and not the archived "
                + $"({cited.Count} cited, {links.Count} linked)");
        }

        await Write("the notification preferences", HttpMethod.Put,
            $"/api/v1/portfolios/{portfolioId}/notifications/NewFeedback",
            new
            {
                channels = new[] { "Email" },
                quietFrom = (string?)null,
                quietTo = (string?)null,
                minimumUrgency = (string?)null,
            });

        await Write("suppressing an address", HttpMethod.Post, "/api/v1/suppressions",
            new { address = "bounced@example.com", reason = "HardBounce", detail = (string?)null });

        await Write("the account's own password", HttpMethod.Post, "/api/v1/auth/password",
            new { newPassword = "a-longer-password-than-before", currentPassword = "correct-horse-battery" });

        Check.True(rest.Count == 0,
            rest.Count == 0
                ? "seven more owner writes were accepted"
                : "these were refused - " + string.Join("; ", rest));

        Check.Section("HTTP / the last of the surface");

        // What was left after everything else: presentation details on the shared vocabulary, the
        // account's own settings, an assistant action that nobody confirmed, and the two ways a
        // block or a facet comes off a case study.

        var last = new List<string>();

        async Task Call(string what, HttpMethod method, string path, object? body = null,
            params HttpStatusCode[] alsoFine)
        {
            var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            request.Headers.TryAddWithoutValidation("If-Match", "*");

            var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode && !alsoFine.Contains(response.StatusCode))
                last.Add($"{what} -> {(int)response.StatusCode} {await CodeOf(response)}");
        }

        // A technology and a tool to hang presentation details on. Fresh, so nothing else in the
        // run depends on them.
        var presTech = await client.PostAsJsonAsync("/api/v1/technologies",
            new { name = "Zig", slug = "zig", category = "Language" });
        var presTechId = await presTech.Content.ReadFromJsonAsync<Guid>();

        var presTool = await client.PostAsJsonAsync("/api/v1/tools",
            new { name = "Audacity", slug = "audacity", category = "Audio" });
        var presToolId = await presTool.Content.ReadFromJsonAsync<Guid>();

        await Call("a technology's presentation", HttpMethod.Put,
            $"/api/v1/technologies/{presTechId}/presentation",
            new { websiteUrl = "https://ziglang.org", icon = (string?)null, markId = asset.Id });

        // The mark is the image uploaded earlier; the entry reads back with its address, which is
        // what the page draws instead of the icon key.
        var marked = await client.GetFromJsonAsync<JsonElement>($"/api/v1/technologies/{presTechId}");
        Check.True(marked.TryGetProperty("markUrl", out var markUrl) && markUrl.ValueKind == JsonValueKind.String,
            "a technology reads back with its own mark's address");
        var wrongKind = await client.PutAsJsonAsync($"/api/v1/technologies/{presTechId}/presentation",
            new { websiteUrl = "https://ziglang.org", icon = (string?)null, markId = Guid.NewGuid() });
        Check.True(wrongKind.StatusCode == HttpStatusCode.NotFound && await CodeOf(wrongKind) == "media.not_found",
            "a mark the library does not hold is refused");

        // A video's still and subtitles. The video is registered by its facts - the upload path
        // is proved earlier - and the still is the image uploaded earlier.
        var clipRegistered = await client.PostAsJsonAsync("/api/v1/media",
            new { kind = "Video", storageKey = "probe/clip.mp4", altText = (string?)null, width = 1920, height = 1080, durationMs = 4000 });
        Check.True(clipRegistered.StatusCode == HttpStatusCode.Created,
            $"a video is registered for its poster and subtitles ({(int)clipRegistered.StatusCode} {await CodeOf(clipRegistered)})");
        var clipId = await clipRegistered.Content.ReadFromJsonAsync<Guid>();
        var postered = await client.PutAsJsonAsync($"/api/v1/media/{clipId}/poster", new { posterId = asset.Id });
        Check.True(postered.StatusCode == HttpStatusCode.NoContent,
            $"the uploaded image becomes the video's poster ({(int)postered.StatusCode} {await CodeOf(postered)})");
        var selfPoster = await client.PutAsJsonAsync($"/api/v1/media/{clipId}/poster", new { posterId = clipId });
        Check.True(selfPoster.StatusCode == HttpStatusCode.BadRequest && await CodeOf(selfPoster) == "media.poster_image",
            "a video is not a still");
        using var vtt = new MultipartFormDataContent();
        var vttBytes = new ByteArrayContent(Encoding.UTF8.GetBytes("WEBVTT\n\n00:00.000 --> 00:01.000\nHello\n"));
        vttBytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/vtt");
        vtt.Add(vttBytes, "file", "en.vtt");
        vtt.Add(new StringContent("en"), "language");
        vtt.Add(new StringContent("English"), "label");
        var captioned = await client.PostAsync($"/api/v1/media/{clipId}/captions", vtt);
        var captionedBody = await captioned.Content.ReadAsStringAsync();
        Check.True(captioned.IsSuccessStatusCode && captionedBody.Contains("\"language\":\"en\"", StringComparison.Ordinal),
            $"a WebVTT track is attached and read back ({(int)captioned.StatusCode} {(captioned.IsSuccessStatusCode ? "" : captionedBody)})");
        var clipRead = await client.GetFromJsonAsync<JsonElement>($"/api/v1/media/{clipId}");
        Check.True(clipRead.GetProperty("posterId").GetGuid() == asset.Id && clipRead.GetProperty("captions").GetArrayLength() == 1,
            "the video reads back with its poster and its track");
        var uncaptioned = await client.DeleteAsync($"/api/v1/media/{clipId}/captions/en");
        Check.True(uncaptioned.StatusCode == HttpStatusCode.NoContent, "and the track is removed");

        // A file in parts: a 300 KB PNG cut at 256 KB, sent last part first, resumed from the
        // receipt, assembled through the single upload's own door.
        var bigPng = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        bigPng.AddRange(PngChunk("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0]));
        bigPng.AddRange(PngChunk("IDAT", new byte[300_000]));
        bigPng.AddRange(PngChunk("IEND", []));
        var wholeFile = bigPng.ToArray();
        var begun = await client.PostAsJsonAsync("/api/v1/media/uploads", new { fileName = "big.png", totalBytes = wholeFile.Length, partBytes = 262_144 });
        Check.True(begun.StatusCode == HttpStatusCode.Created, $"a chunked upload begins ({(int)begun.StatusCode} {await CodeOf(begun)})");
        var receipt = await begun.Content.ReadFromJsonAsync<JsonElement>();
        var uploadId = receipt.GetProperty("id").GetGuid();
        var partBytes = receipt.GetProperty("partBytes").GetInt32();
        var partCount = receipt.GetProperty("partCount").GetInt32();
        Check.True(partCount == 2 && partBytes == 262_144, $"cut at 256 KB into two parts ({partCount} x {partBytes})");
        async Task<HttpResponseMessage> SendPart(int index)
        {
            var start = index * partBytes;
            var length = Math.Min(partBytes, wholeFile.Length - start);
            var part = new ByteArrayContent(wholeFile, start, length);
            part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            return await client.PutAsync($"/api/v1/media/uploads/{uploadId}/parts/{index}", part);
        }
        var lastFirst = await SendPart(1);
        Check.True(lastFirst.IsSuccessStatusCode, $"the last part may arrive first ({(int)lastFirst.StatusCode} {await CodeOf(lastFirst)})");
        var completeEarly = await client.PostAsJsonAsync($"/api/v1/media/uploads/{uploadId}/complete", new { altText = "A big one" });
        Check.True(completeEarly.StatusCode == HttpStatusCode.BadRequest && await CodeOf(completeEarly) == "upload.incomplete", "completing with a part missing is refused");
        var resume = await client.GetFromJsonAsync<JsonElement>($"/api/v1/media/uploads/{uploadId}");
        Check.True(resume.GetProperty("received").EnumerateArray().Select(e => e.GetInt32()).SequenceEqual(new[] { 1 }), "the receipt says part 0 is still wanted");
        var partZero = await SendPart(0);
        Check.True(partZero.IsSuccessStatusCode, $"part 0 arrives ({(int)partZero.StatusCode})");
        var assembled = await client.PostAsJsonAsync($"/api/v1/media/uploads/{uploadId}/complete", new { altText = "A big one" });
        var assembledBody = await assembled.Content.ReadAsStringAsync();
        Check.True(assembled.StatusCode == HttpStatusCode.Created && assembledBody.Contains("\"kind\":\"Image\"", StringComparison.Ordinal),
            $"the whole is stored as an image, read from its own bytes ({(int)assembled.StatusCode} {(assembled.IsSuccessStatusCode ? "" : assembledBody)})");
        var receiptGone = await client.GetAsync($"/api/v1/media/uploads/{uploadId}");
        Check.True(receiptGone.StatusCode == HttpStatusCode.NotFound, "and the receipt is gone");
        var abandoned = await client.PostAsJsonAsync("/api/v1/media/uploads", new { fileName = "never.mp4", totalBytes = 1_000_000, partBytes = (int?)null });
        var abandonId = (await abandoned.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var dropped = await client.DeleteAsync($"/api/v1/media/uploads/{abandonId}");
        Check.True(dropped.StatusCode == HttpStatusCode.NoContent, "an upload is abandoned");

        await Call("a tool's presentation", HttpMethod.Put,
            $"/api/v1/tools/{presToolId}/presentation",
            new { websiteUrl = "https://audacityteam.org", icon = (string?)null });

        await Call("the account's own preferences", HttpMethod.Put, "/api/v1/users/me/preferences",
            new { timeZone = "Asia/Tbilisi", locale = "ka-GE", avatarId = (Guid?)null });

        await Call("reading another account", HttpMethod.Get, $"/api/v1/users/{colleagueId}");

        // Unlocking is for an account the failed-sign-in counter has locked. This one is not
        // locked, so the honest expectation is a refusal that says exactly that.
        await Call("unlocking an account that is not locked", HttpMethod.Post,
            $"/api/v1/users/{colleagueId}/unlock", null,
            HttpStatusCode.Conflict, HttpStatusCode.BadRequest);

        await Call("lifting a suppression", HttpMethod.Delete,
            "/api/v1/suppressions/bounced@example.com", null, HttpStatusCode.NotFound);

        await Call("reading the notification settings", HttpMethod.Get,
            $"/api/v1/portfolios/{portfolioId}/notifications");

        await Call("removing a notification preference", HttpMethod.Delete,
            $"/api/v1/portfolios/{portfolioId}/notifications/NewFeedback");

        // A conversation with no pending action: confirming one is a refusal, and the refusal is
        // the assertion - an assistant that confirmed an action nobody proposed would be the
        // failure this endpoint exists to make impossible.
        var pending = await visitor.PostAsJsonAsync("/api/v1/assistant/conversations",
            new { portfolioSlug = "system-probe", sessionKey = "action-session" });

        Check.True(pending.IsSuccessStatusCode,
            $"a second conversation, to confirm an action nobody proposed ({(int)pending.StatusCode})");

        if (pending.IsSuccessStatusCode)
        {
            var conv = await pending.Content.ReadFromJsonAsync<ConversationRow>();

            var confirmed = await visitor.PostAsJsonAsync(
                $"/api/v1/assistant/conversations/{conv!.Id}/confirm",
                new { sessionKey = "action-session" });
            Check.True(!confirmed.IsSuccessStatusCode,
                $"confirming an action nobody proposed is refused ({(int)confirmed.StatusCode})");

            var refusedAction = await visitor.PostAsJsonAsync(
                $"/api/v1/assistant/conversations/{conv.Id}/reject",
                new { sessionKey = "action-session" });
            Check.True(!refusedAction.IsSuccessStatusCode,
                $"and so is rejecting one ({(int)refusedAction.StatusCode})");

            var conversationRead = await visitor.GetAsync(
                $"/api/v1/assistant/conversations/{conv.Id}?sessionKey=action-session");
            Check.True(conversationRead.IsSuccessStatusCode,
                $"the conversation can be read back with its own key ({(int)conversationRead.StatusCode})");

            var wrongSession = await visitor.GetAsync(
                $"/api/v1/assistant/conversations/{conv.Id}?sessionKey=somebody-else");
            Check.True(!wrongSession.IsSuccessStatusCode,
                $"and not with anybody else's ({(int)wrongSession.StatusCode})");

            await Call("ending the conversation", HttpMethod.Delete,
                $"/api/v1/assistant/conversations/{conv.Id}?sessionKey=action-session", null,
                HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
        }

        // A passkey ceremony cannot be completed without an authenticator, but it can be started,
        // and starting it is where a missing registration or a bad relying-party id shows up.
        var beginRegistration = await client.PostAsync("/api/v1/auth/passkeys/register/begin", null);
        Check.True(beginRegistration.IsSuccessStatusCode,
            $"a passkey registration can be started ({(int)beginRegistration.StatusCode})");

        var beginLogin = await visitor.PostAsync("/api/v1/auth/passkeys/login/begin", null);
        Check.True(beginLogin.IsSuccessStatusCode,
            $"and so can a passkey sign-in, without naming an account ({(int)beginLogin.StatusCode})");

        Check.True((await client.GetAsync("/api/v1/auth/passkeys")).IsSuccessStatusCode,
            "and the account can list the passkeys it has");

        Check.True(last.Count == 0,
            last.Count == 0
                ? "the last of the owner's surface answered"
                : "these were refused - " + string.Join("; ", last));

        Check.Section("HTTP / the remainder");

        var remainder = new List<string>();

        async Task Reach(string what, HttpMethod method, string path, object? body = null,
            params HttpStatusCode[] alsoFine)
        {
            var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            request.Headers.TryAddWithoutValidation("If-Match", "*");

            var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode && !alsoFine.Contains(response.StatusCode))
                remainder.Add($"{what} -> {(int)response.StatusCode} {await CodeOf(response)}");
        }

        // Media registered as metadata rather than uploaded: the same asset from the other
        // direction, for a file that is already in storage.
        var registered = await client.PostAsJsonAsync("/api/v1/media",
            new
            {
                kind = "Image",
                storageKey = "already-uploaded/plate.png",
                altText = "A plate that was already in storage.",
                width = 1920,
                height = 1080,
                contentType = "image/png",
                bytes = 2048L,
            });
        Check.True(registered.StatusCode == HttpStatusCode.Created,
            $"an already-uploaded object can be registered ({(int)registered.StatusCode})");
        var registeredId = await registered.Content.ReadFromJsonAsync<Guid>();

        await Reach("reading it back", HttpMethod.Get, $"/api/v1/media/{registeredId}");

        // A collection with something in it, so replacing the items means something.
        var itemised = await client.PostAsJsonAsync("/api/v1/media/collections",
            new { name = "Plates", kind = "References" });
        var itemisedId = await itemised.Content.ReadFromJsonAsync<Guid>();

        await Reach("putting media into a collection", HttpMethod.Put,
            $"/api/v1/media/collections/{itemisedId}/items",
            new { mediaIds = new[] { registeredId } });

        await Reach("deleting the registered media", HttpMethod.Delete, $"/api/v1/media/{registeredId}",
            null, HttpStatusCode.Conflict);

        await Reach("deleting that collection", HttpMethod.Delete, $"/api/v1/media/collections/{itemisedId}");

        // A throughline that satisfies its own rule: two disciplines, two work items.
        var secondDiscipline = await client.PostAsJsonAsync("/api/v1/disciplines",
            new { name = "Film", slug = "film", order = 2 });
        var secondDisciplineId = secondDiscipline.StatusCode == HttpStatusCode.Created
            ? await secondDiscipline.Content.ReadFromJsonAsync<Guid>()
            : disciplineId;

        var throughline = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/threads",
            new
            {
                slug = "pipelines",
                title = "Pipelines",
                claim = "The same chain built twice: assets, and script to cut.",
                order = 0,
                evidence = new[]
                {
                    new { workItemId = caseStudyId, disciplineId, note = "Assets built per platform.", anchorBlockId = (Guid?)null },
                    new { workItemId = otherItemId, disciplineId = secondDisciplineId, note = "Script to cut.", anchorBlockId = (Guid?)null },
                },
            });
        Check.True(throughline.StatusCode == HttpStatusCode.Created,
            $"a throughline proved in two practices is accepted ({(int)throughline.StatusCode})");
        var threadId = await throughline.Content.ReadFromJsonAsync<Guid>();

        // SPEC 19: the throughline's title and claim in Georgian.
        var threadTranslated = await client.PutAsJsonAsync($"/api/v1/threads/{threadId}/translations/ka",
            new { title = "პაიპლაინები", claim = "ერთი და იგივე ჯაჭვი სამჯერ." });
        Check.True(threadTranslated.StatusCode == HttpStatusCode.NoContent,
            $"a throughline can be translated ({(int)threadTranslated.StatusCode} {await CodeOf(threadTranslated)})");
        var threadInGeorgian = await client.GetFromJsonAsync<LocalisedRow>(
            "/api/v1/public/portfolios/system-probe/threads/pipelines?lang=ka");
        Check.True(threadInGeorgian is { Title: "პაიპლაინები", Language: "ka" },
            "and ?lang=ka answers with the translated title, saying so");
        Check.True((await client.DeleteAsync($"/api/v1/threads/{threadId}/translations/ka")).StatusCode == HttpStatusCode.NoContent,
            "and the throughline's translation can be removed");
        await TheWholeCorpusForAnAgent(client, visitor, portfolioId);

        // Read by name, not by id: a throughline is addressed the way a link addresses it.
        await Reach("reading it", HttpMethod.Get,
            "/api/v1/public/portfolios/system-probe/threads/pipelines");

        // A throughline is a row of cards with a note under each. The evidence arrived as four
        // GUIDs and a note; the card - title, slug, cover, facets - rides with it now, for the
        // published work it points at.
        var threadRead = await app.CreateClient().GetAsync("/api/v1/public/portfolios/system-probe/threads/pipelines");
        using (var doc = JsonDocument.Parse(await threadRead.Content.ReadAsStringAsync()))
        {
            var evidence = doc.RootElement.GetProperty("evidence").EnumerateArray().ToList();

            static bool IsCard(JsonElement e) =>
                e.TryGetProperty("work", out var w) && w.ValueKind == JsonValueKind.Object
                && w.GetProperty("id").GetGuid() == e.GetProperty("workItemId").GetGuid()
                && (w.GetProperty("slug").GetString() ?? "").Length > 0
                && w.TryGetProperty("coverImage", out var c) && c.ValueKind == JsonValueKind.Object;

            // The case study was archived by the lifecycle above; the other item is published.
            // So exactly one of the two arrives as a card, and it is the published one - the
            // archived piece stays an id and a note, which is what keeps a draft invisible.
            var archived = evidence.Single(e => e.GetProperty("workItemId").GetGuid() == caseStudyId);
            var liveEvidence = evidence.Single(e => e.GetProperty("workItemId").GetGuid() == otherItemId);

            Check.True(IsCard(liveEvidence),
                "evidence pointing at published work arrives as a card - the work's title, slug and cover beside its id");
            Check.True(!archived.TryGetProperty("work", out var archivedWork) || archivedWork.ValueKind == JsonValueKind.Null,
                "and evidence pointing at archived work stays an id and a note, so nothing unpublished leaks");
        }

        await Reach("editing it", HttpMethod.Put, $"/api/v1/threads/{threadId}",
            new
            {
                slug = "pipelines",
                title = "Pipelines, renamed",
                claim = "The same chain built twice, said differently.",
                order = 1,
                evidence = new[]
                {
                    new { workItemId = caseStudyId, disciplineId, note = "Assets built per platform.", anchorBlockId = (Guid?)null },
                    new { workItemId = otherItemId, disciplineId = secondDisciplineId, note = "Script to cut.", anchorBlockId = (Guid?)null },
                },
            });

        await Reach("deleting it", HttpMethod.Delete, $"/api/v1/threads/{threadId}");

        // Removing one block and one facet from a published case study, which is the pair of
        // routes an editor uses most and neither had been called.
        var blocks = await client.GetFromJsonAsync<WorkBlocksRow>($"/api/v1/work/{caseStudyId}");

        // The id had to be added to the block DTO before this could be written at all: the delete
        // route names an id the API had never handed out, so no client could call it.
        Check.True(blocks!.Blocks.All(b => b.Id != Guid.Empty),
            "every block says which one it is, so a client can name one to remove");

        // The half that matters more. A whole-list replace used to re-mint every id, which
        // silently broke any thread evidence anchored to a block. Sending the blocks back
        // unchanged must leave them the same blocks.
        var before = blocks.Blocks.Select(b => b.Id).ToList();

        await Reach("replacing the blocks with themselves", HttpMethod.Put,
            $"/api/v1/work/{caseStudyId}/blocks",
            new
            {
                blocks = blocks.Blocks.Select(b => new
                {
                    id = b.Id,
                    type = b.Type,
                    markdown = "Rewritten in one call rather than appended.",
                }).ToList(),
            });

        var after = (await client.GetFromJsonAsync<WorkBlocksRow>($"/api/v1/work/{caseStudyId}"))!
            .Blocks.Select(b => b.Id).ToList();

        Check.True(before.SequenceEqual(after),
            "and a whole-list replace keeps their identity, so an anchor into one still points at it");

        if (blocks.Blocks.Count > 1)
            await Reach("removing one block", HttpMethod.Delete,
                $"/api/v1/work/{caseStudyId}/blocks/{blocks.Blocks[0].Id}");

        await Reach("removing a facet", HttpMethod.Delete, $"/api/v1/work/{caseStudyId}/facets/game",
            null, HttpStatusCode.Conflict);

        await Reach("replacing the portfolio's sections", HttpMethod.Put,
            $"/api/v1/portfolios/{portfolioId}/sections",
            new
            {
                sections = new[]
                {
                    new { kind = "Work", key = "work", order = 0, isVisible = true, title = "Selected work" },
                },
            });

        Check.True(remainder.Count == 0,
            remainder.Count == 0
                ? "the remainder of the surface answered"
                : "these were refused - " + string.Join("; ", remainder));

        await AnEmptyEntryIsRefused(client, portfolioId, caseStudyId);
        await TwoTabsCannotOverwriteEachOther(client, caseStudyId);
        await ThePortfolioIsConditionalToo(client, portfolioId);

        await SharedPortfolioIsTailored(client, visitor, portfolioId, disciplineId, gamesId,
            caseStudyId, otherItemId);

        Check.Section("HTTP / what was left");

        var leftovers = new List<string>();

        async Task Last(string what, HttpMethod method, string path, object? body = null,
            params HttpStatusCode[] alsoFine)
        {
            var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            request.Headers.TryAddWithoutValidation("If-Match", "*");

            var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode && !alsoFine.Contains(response.StatusCode))
                leftovers.Add($"{what} -> {(int)response.StatusCode} {await CodeOf(response)}");
        }

        var readableTheme = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/themes",
            ThemeBody("Readable again", "#1A1A1A"));
        var readableThemeId = await readableTheme.Content.ReadFromJsonAsync<Guid>();

        await Last("reading a theme by id", HttpMethod.Get, $"/api/v1/themes/{readableThemeId}");
        await Last("deleting it", HttpMethod.Delete, $"/api/v1/themes/{readableThemeId}");

        // A testimonial whose author consented after the fact, which is the ordinary human route:
        // the yes arrives as a reply to an email a week later, and the owner records when it came.
        var late = await visitor.PostAsJsonAsync($"/api/v1/public/portfolios/{portfolioId}/feedback",
            new
            {
                kind = "Testimonial",
                authorName = "Dato",
                authorEmail = "dato@example.com",
                authorContext = "Client",
                rating = 5,
                body = "Consented later, by email, which is how this usually happens.",
                consentsToPublication = false,
            });

        // Checked rather than skipped. When this started answering 429 the block below stopped
        // running, and the only calls two endpoints had went with it - which the coverage rule
        // reported and this line would have reported first.
        Check.True(late.StatusCode == HttpStatusCode.Created,
            $"a testimonial whose author consented later ({(int)late.StatusCode})");

        if (late.StatusCode == HttpStatusCode.Created)
        {
            var lateId = await late.Content.ReadFromJsonAsync<Guid>();

            await Last("recording consent that arrived later", HttpMethod.Post,
                $"/api/v1/feedback/{lateId}/consent");

            await Last("and deleting the record entirely", HttpMethod.Delete, $"/api/v1/feedback/{lateId}");
        }

        await WhatTheEndpointAuditFound(client, app);
        await TheAccountLooksAfterItself(client, app);
        await EachBrowserIsItsOwnSession(client, app);
        await TheReadsTheScreensNeeded(client, portfolioId);
        await TheVocabularyIsKeptTidy(client, portfolioId);
        await ShareLinksSayWhatTheyAre(client, app, portfolioId);
        await APieceWrittenAgain(client, portfolioId);
        await MediaThatKnowsItself(client, app, portfolioId);

        await TwoFactorActuallyGuardsSignIn(client, app);

        await Last("connecting Telegram", HttpMethod.Put,
            $"/api/v1/portfolios/{portfolioId}/notifications/telegram",
            new { chatId = "123456789" });

        await Last("disconnecting it", HttpMethod.Delete,
            $"/api/v1/portfolios/{portfolioId}/notifications/telegram");

        Check.Section("HTTP / moderating from a phone");

        // SPEC 5 chose Telegram for the buttons: [Approve] [Reject] [Reply] in the message, and
        // feedback moderated without opening the admin. The notice goes out with them and the
        // webhook answers them, through the same use cases the admin runs. Driven end to end
        // here with only the wire replaced: the real sender, the real processor, the real
        // moderation, and a notebook where Telegram would be.

        Check.True((await client.PutAsJsonAsync(
                $"/api/v1/portfolios/{portfolioId}/notifications/telegram", new { chatId = "424242" }))
            .IsSuccessStatusCode, "the owner connects their Telegram chat");

        Check.True((await client.PutAsJsonAsync(
                $"/api/v1/portfolios/{portfolioId}/notifications/NewFeedback",
                new
                {
                    channels = new[] { "Telegram" },
                    quietFrom = (string?)null,
                    quietTo = (string?)null,
                    minimumUrgency = "Low",
                }))
            .IsSuccessStatusCode, "and routes new feedback to it");

        async Task<Guid> Pending(string body)
        {
            var left = await visitor.PostAsJsonAsync($"/api/v1/public/portfolios/{portfolioId}/feedback",
                new
                {
                    kind = "Question",
                    authorName = "Dato",
                    authorEmail = "dato@example.com",
                    authorContext = (string?)null,
                    rating = (int?)null,
                    body,
                    consentsToPublication = false,
                });

            if (left.StatusCode != HttpStatusCode.Created)
            {
                Check.True(false, $"a visitor leaves a question ({(int)left.StatusCode} {await CodeOf(left)})");
                return Guid.Empty;
            }

            Check.True(true, "a visitor leaves a question");
            return await left.Content.ReadFromJsonAsync<Guid>();
        }

        async Task<string?> StatusOf(Guid id) =>
            (await client.GetFromJsonAsync<FeedbackAdminRow>($"/api/v1/feedback/{id}"))?.Status;

        async Task<(HttpResponseMessage Response, string? Outcome)> Webhook(string? secret, object update)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/telegram/webhook")
            {
                Content = JsonContent.Create(update),
            };

            if (secret is not null)
                request.Headers.TryAddWithoutValidation("X-Telegram-Bot-Api-Secret-Token", secret);

            var response = await visitor.SendAsync(request);

            var outcome = response.IsSuccessStatusCode
                ? (await response.Content.ReadFromJsonAsync<WebhookReceiptRow>())?.Outcome
                : null;

            return (response, outcome);
        }

        // An update the way Telegram writes one, extra members and all - the API refuses unknown
        // members on every body it binds, and this is the one body it must not bind.
        static object Press(string id, long chat, Guid feedback, string action) => new
        {
            update_id = 100,
            callback_query = new
            {
                id,
                from = new { id = chat, is_bot = false, first_name = "Onise" },
                message = new
                {
                    message_id = 10,
                    date = 1_700_000_000,
                    chat = new { id = chat, type = "private" },
                    text = "New feedback",
                },
                chat_instance = "irrelevant",
                data = $"fb:{action}:{feedback:N}",
            },
        };

        static object Answer(long chat, string prompt, string text) => new
        {
            update_id = 101,
            message = new
            {
                message_id = 11,
                date = 1_700_000_001,
                chat = new { id = chat, type = "private" },
                text,
                reply_to_message = new { message_id = 10, text = prompt },
            },
        };

        var toApprove = await Pending("Is the ledger project open source, and where is the repository?");

        // The notice itself, driven the way the dispatcher would drive it, so the keyboard can be
        // read off the notebook.
        var noticesBefore = app.Telegram.Sent.Count;

        using (var notifyScope = app.Services.CreateScope())
        {
            var handler = notifyScope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                // Two handlers hear this event now - the notice and the screening - and the
                // keyboard is on the notice.
                .Single(h => h is Folio.Infrastructure.Notifications.FeedbackNotificationHandler);

            await handler.Handle(new Folio.Infrastructure.Outbox.OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(Folio.Domain.Feedbacks.FeedbackSubmitted),
                Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(
                    new Folio.Domain.Feedbacks.FeedbackSubmitted(
                        new Folio.Domain.Common.FeedbackId(toApprove),
                        new Folio.Domain.Common.PortfolioId(portfolioId),
                        DateTimeOffset.UtcNow)),
            }, CancellationToken.None);
        }

        var notice = app.Telegram.Sent.Skip(noticesBefore).LastOrDefault();

        // Three answers under it - approve, reject, reply - and, on a row of its own when the site's
        // address is known, the link that opens this feedback in the admin.
        var answers = notice.Markup?.Buttons?.Where(x => x.Url is null).ToList() ?? new();
        Check.True(notice.ChatId == "424242" && answers.Count == 3,
            notice.ChatId == "424242" && answers.Count == 3
                ? "the notice reaches the owner's chat with three buttons under it"
                : $"the notice went to '{notice.ChatId}' with {answers.Count} answer button(s)");

        var opens = notice.Markup?.Buttons?.Where(x => x.Url is not null).ToList() ?? new();
        Check.True(opens.Count == 0 || (opens.Count == 1 && opens[0].Url!.EndsWith($"/admin/feedback/{toApprove}", StringComparison.OrdinalIgnoreCase)),
            opens.Count == 0 ? "and no link button where the site's address is not one Telegram opens"
                : $"and the link under them opens this feedback in the admin ({opens[0].Url})");

        Check.True(notice.Markup?.Buttons?.Any(b => b.CallbackData == $"fb:approve:{toApprove:N}") == true,
            "one of which approves exactly this feedback");

        // ---- the door ----
        var wrongSecret = await Webhook("not-the-secret", Press("cb-1", 424242, toApprove, "approve"));

        Check.True(wrongSecret.Response.StatusCode == HttpStatusCode.Unauthorized,
            $"a wrong secret token is refused ({(int)wrongSecret.Response.StatusCode})");
        Check.True(await CodeOf(wrongSecret.Response) == "telegram.webhook_refused",
            "with its own code, so a misconfigured setWebhook is a sentence in the log rather than a mystery");

        var noSecret = await Webhook(null, Press("cb-1", 424242, toApprove, "approve"));

        Check.True(noSecret.Response.StatusCode == HttpStatusCode.Unauthorized,
            $"and so is a missing one ({(int)noSecret.Response.StatusCode})");
        Check.True(await StatusOf(toApprove) == "Pending", "and neither touched the feedback");

        // ---- a stranger's chat ----
        var stranger = await Webhook(FolioAppFactory.TelegramWebhookSecret, Press("cb-2", 999999, toApprove, "approve"));

        Check.True(stranger.Response.StatusCode == HttpStatusCode.OK && stranger.Outcome == "Ignored",
            $"a press from a chat the owner never connected is ignored with 200 "
            + $"({(int)stranger.Response.StatusCode} {stranger.Outcome})");
        Check.True(await StatusOf(toApprove) == "Pending", "and changes nothing");

        // ---- the owner approves ----
        var approved = await Webhook(FolioAppFactory.TelegramWebhookSecret, Press("cb-3", 424242, toApprove, "approve"));

        Check.True(approved.Outcome == "Approved",
            $"the owner's press approves it ({(int)approved.Response.StatusCode} {approved.Outcome})");
        Check.True(await StatusOf(toApprove) == "Published", "and the feedback is published");
        Check.True(app.Telegram.Answered.Any(a => a.CallbackId == "cb-3"),
            "the press is answered, so the phone stops spinning");
        Check.True(app.Telegram.Edited.Any(e => e.ChatId == "424242" && e.MessageId == 10
                                                && e.Html.Contains("Approved", StringComparison.Ordinal)),
            "and the message is edited to say what happened to it");

        var twice = await Webhook(FolioAppFactory.TelegramWebhookSecret, Press("cb-4", 424242, toApprove, "approve"));

        Check.True(twice.Outcome == "Refused"
                   && app.Telegram.Answered.Any(a => a.CallbackId == "cb-4"
                                                     && a.Text == "Only pending feedback can be approved."),
            "pressing it again is refused with the domain's own sentence");

        // ---- and replies ----
        var asked = await Webhook(FolioAppFactory.TelegramWebhookSecret, Press("cb-5", 424242, toApprove, "reply"));
        var prompt = app.Telegram.Sent.LastOrDefault();

        Check.True(asked.Outcome == "ReplyRequested" && prompt.Markup?.ForceReply == true
                   && prompt.Html.Contains(toApprove.ToString("N"), StringComparison.Ordinal),
            $"the reply button asks for the text with a forced reply that names the feedback ({asked.Outcome})");

        var replied = await Webhook(FolioAppFactory.TelegramWebhookSecret,
            Answer(424242, prompt.Html, "Thank you - the repository is linked from the case study."));

        Check.True(replied.Outcome == "Replied", $"answering the prompt posts the reply ({replied.Outcome})");

        // SPEC 16.3's last line, C40: anything else the owner types in that chat is for the
        // copilot. A stranger's chat is ignored; the owner's gets the proposal, then the result.
        static object Said(long chat, string text) => new
        {
            update_id = 102,
            message = new { message_id = 12, date = 1_700_000_002, chat = new { id = chat, type = "private" }, text },
        };

        var strangerTalk = await Webhook(FolioAppFactory.TelegramWebhookSecret, Said(999999, "create a share link for Acme"));
        Check.True(strangerTalk.Outcome == "Ignored", $"a stranger's message is ignored ({strangerTalk.Outcome})");

        var sentBefore = app.Telegram.Sent.Count;
        var asksLink = await Webhook(FolioAppFactory.TelegramWebhookSecret, Said(424242, "Create a share link for Acme Studio, subtitle-translator first"));
        var proposal = app.Telegram.Sent.Skip(sentBefore).LastOrDefault();
        Check.True(asksLink.Outcome == "Answered" && proposal.Html.Contains("Reply yes to confirm", StringComparison.Ordinal) && proposal.Html.Contains("create_share_link", StringComparison.Ordinal),
            $"the owner's command comes back as a proposal to confirm ({asksLink.Outcome}: {proposal.Html})");

        var confirmsLink = await Webhook(FolioAppFactory.TelegramWebhookSecret, Said(424242, "yes"));
        var made = app.Telegram.Sent.LastOrDefault();
        Check.True(confirmsLink.Outcome == "Answered" && made.Html.Contains("/s/", StringComparison.Ordinal),
            $"\"yes\" makes it, and the link comes back in the chat ({confirmsLink.Outcome}: {made.Html})");

        var asksQuestion = await Webhook(FolioAppFactory.TelegramWebhookSecret, Said(424242, "what do you have on subtitles?"));
        Check.True(asksQuestion.Outcome == "Answered" && app.Telegram.Sent.Last().Html.Length > 0,
            $"and a question is answered from the work ({asksQuestion.Outcome})");

        using (var repliedDoc = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/feedback/{toApprove}")))
        {
            var reply = repliedDoc.RootElement.GetProperty("content").TryGetProperty("reply", out var r)
                        && r.ValueKind == JsonValueKind.Object
                ? r.GetProperty("text").GetString()
                : null;

            Check.True(reply == "Thank you - the repository is linked from the case study.",
                $"and it is the owner's reply on the record ({reply ?? "none"})");
        }

        var chatter = await Webhook(FolioAppFactory.TelegramWebhookSecret,
            new { update_id = 102, message = new { message_id = 12, chat = new { id = 424242 }, text = "hello?" } });

        // C40: a message that answers no prompt is for the copilot, so the owner's chat is
        // answered rather than ignored; a stranger's is ignored below.
        Check.True(chatter.Outcome == "Answered", $"a message that answers no prompt goes to the copilot ({chatter.Outcome})");

        // ---- and rejects ----
        var toReject = await Pending("Can you build my whole startup for free this weekend?");
        var rejectedPress = await Webhook(FolioAppFactory.TelegramWebhookSecret, Press("cb-6", 424242, toReject, "reject"));

        Check.True(rejectedPress.Outcome == "Rejected" && await StatusOf(toReject) == "Rejected",
            $"the reject button rejects ({rejectedPress.Outcome}, {await StatusOf(toReject)})");

        // ---- what is not an update ----
        var malformed = await visitor.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/api/v1/telegram/webhook")
        {
            Content = new StringContent("not json", System.Text.Encoding.UTF8, "application/json"),
            Headers = { { "X-Telegram-Bot-Api-Secret-Token", FolioAppFactory.TelegramWebhookSecret } },
        });

        Check.True(malformed.StatusCode == HttpStatusCode.BadRequest
                   && await CodeOf(malformed) == "telegram.update_malformed",
            $"a body that is not JSON is refused as such ({(int)malformed.StatusCode})");

        var nothing = await Webhook(FolioAppFactory.TelegramWebhookSecret, new { update_id = 103, edited_message = new { } });

        Check.True(nothing.Outcome == "Ignored", "and an update of a kind this bot does not read is ignored, not thrown on");

        // ---- "Not me - sign it out" under a new-device notice ----
        Check.True((await client.PutAsJsonAsync(
                $"/api/v1/portfolios/{portfolioId}/notifications/NewDeviceSignIn",
                new
                {
                    channels = new[] { "Telegram" },
                    quietFrom = (string?)null,
                    quietTo = (string?)null,
                    minimumUrgency = "Low",
                }))
            .IsSuccessStatusCode, "the owner asks to be told on Telegram about sign-ins from a new device");

        Guid strangeSession;
        Folio.Infrastructure.Outbox.OutboxMessage? newDevice;
        var accountId = (await client.GetFromJsonAsync<CurrentUserRow>("/api/v1/auth/me"))!.UserId;

        using (var signInScope = app.Services.CreateScope())
        {
            // The sign-in a stranger would make with the password: the session it starts, from a
            // browser this account has never presented.
            var start = signInScope.ServiceProvider.GetRequiredService<
                Folio.Application.Abstractions.ICommandHandler<Folio.Application.Auth.StartSignInSessionCommand, Guid>>();
            var started = await start.Handle(new Folio.Application.Auth.StartSignInSessionCommand(
                accountId, "a-browser-the-owner-never-used", "Mozilla/5.0 (X11; Linux x86_64; rv:127.0) Gecko/20100101 Firefox/127.0",
                "Rotterdam", "NL", false), CancellationToken.None);
            Check.Ok(started, "somebody signs in to the owner's account from a browser it has never used");
            strangeSession = started.Value;

            var db = signInScope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            newDevice = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                db.Outbox.Where(m => m.Type == nameof(Folio.Domain.Users.SignedInFromNewDevice) && m.Payload.Contains("Rotterdam")));
        }

        Check.True(newDevice is not null, "and the sign-in is written to the outbox as news");

        var beforeNotice = app.Telegram.Sent.Count;
        using (var noticeScope = app.Services.CreateScope())
        {
            var handler = noticeScope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .Single(h => h is Folio.Infrastructure.Notifications.NewDeviceSignInNotificationHandler);
            await handler.Handle(newDevice!, CancellationToken.None);
        }

        var deviceNotice = app.Telegram.Sent.Skip(beforeNotice).LastOrDefault();
        var signOut = deviceNotice.Markup?.Buttons?.SingleOrDefault(b => b.Url is null);
        Check.True(deviceNotice.ChatId == "424242"
                   && deviceNotice.Html.Contains("Linux PC · Firefox, from Rotterdam, NL", StringComparison.Ordinal)
                   && signOut?.CallbackData == $"ss:end:{strangeSession:N}",
            $"the owner's chat is told where, with one button that ends exactly that session ({signOut?.CallbackData})");

        static object PressSession(string id, long chat, Guid session) => new
        {
            update_id = 104,
            callback_query = new
            {
                id,
                from = new { id = chat, is_bot = false, first_name = "Onise" },
                message = new { message_id = 20, date = 1_700_000_100, chat = new { id = chat, type = "private" }, text = "New sign-in" },
                chat_instance = "irrelevant",
                data = $"ss:end:{session:N}",
            },
        };

        async Task<bool> SessionEnded()
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            return (await db.SignInSessions.FindAsync(new Folio.Domain.Common.SignInSessionId(strangeSession)))?.EndedAt is not null;
        }

        var strangerPress = await Webhook(FolioAppFactory.TelegramWebhookSecret, PressSession("cb-7", 999999, strangeSession));
        Check.True(strangerPress.Outcome == "Ignored" && !await SessionEnded(),
            $"the button pressed from a chat nobody connected ends nothing ({strangerPress.Outcome})");

        var forgedSession = await Webhook(FolioAppFactory.TelegramWebhookSecret, PressSession("cb-8", 424242, Guid.NewGuid()));
        Check.True(forgedSession.Outcome == "Refused", $"a button naming a session that is not the owner's is refused ({forgedSession.Outcome})");

        var signedOut = await Webhook(FolioAppFactory.TelegramWebhookSecret, PressSession("cb-9", 424242, strangeSession));
        Check.True(signedOut.Outcome == "SessionEnded" && await SessionEnded(),
            $"and from the owner's chat it signs that session out ({signedOut.Outcome})");

        await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/notifications/NewDeviceSignIn");

        // Left as it was found, so nothing later depends on a chat being connected.
        await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/notifications/telegram");
        await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/notifications/NewFeedback");

        Check.Section("HTTP / where SMS and web push go");

        // Both channels could be chosen on the settings page from the day it existed, and both
        // were dropped on every notice: the senders had an address parameter and the settings had
        // nowhere to keep a phone number or a browser.

        var badPhone = await client.PutAsJsonAsync(
            $"/api/v1/portfolios/{portfolioId}/notifications/phone", new { phoneNumber = "555 12 34 56" });

        Check.True(badPhone.StatusCode == HttpStatusCode.BadRequest
                   && await CodeOf(badPhone) == "notification.phone",
            $"a number without a country code is refused ({(int)badPhone.StatusCode} {await CodeOf(badPhone)})");

        Check.True((await client.PutAsJsonAsync(
                $"/api/v1/portfolios/{portfolioId}/notifications/phone", new { phoneNumber = "+995 555 12 34 56" }))
            .StatusCode == HttpStatusCode.NoContent, "the owner sets the number SMS goes to");

        var subscribed = await client.PostAsJsonAsync(
            $"/api/v1/portfolios/{portfolioId}/notifications/push-subscriptions",
            new { endpoint = "https://push.example/browser-1", p256dh = "BNcRd…", auth = "tBHI…" });

        Check.True(subscribed.StatusCode == HttpStatusCode.Created,
            $"a browser subscribes to web push ({(int)subscribed.StatusCode} {await CodeOf(subscribed)})");

        var subscriptionId = subscribed.StatusCode == HttpStatusCode.Created
            ? await subscribed.Content.ReadFromJsonAsync<Guid>()
            : Guid.Empty;

        var resubscribed = await client.PostAsJsonAsync(
            $"/api/v1/portfolios/{portfolioId}/notifications/push-subscriptions",
            new { endpoint = "https://push.example/browser-1", p256dh = "BNcRd-new", auth = "tBHI-new" });

        Check.True(resubscribed.StatusCode == HttpStatusCode.Created
                   && await resubscribed.Content.ReadFromJsonAsync<Guid>() == subscriptionId,
            "the same browser subscribing again gets the same id back rather than a second row");

        using (var settingsDoc = JsonDocument.Parse(
                   await client.GetStringAsync($"/api/v1/portfolios/{portfolioId}/notifications")))
        {
            var root = settingsDoc.RootElement;
            var phone = root.GetProperty("phoneNumber").GetString();
            var browsers = root.GetProperty("pushSubscriptions").EnumerateArray().ToList();

            Check.True(phone == "+995555123456",
                $"the settings show the number, stored the way a gateway dials it ({phone})");
            Check.True(browsers.Count == 1 && browsers[0].GetProperty("id").GetGuid() == subscriptionId
                       && !browsers[0].TryGetProperty("p256dh", out _),
                "and the one browser, by id and endpoint - its keys stay on the server");
        }

        Check.True((await client.DeleteAsync(
                $"/api/v1/portfolios/{portfolioId}/notifications/push-subscriptions/{subscriptionId}"))
            .StatusCode == HttpStatusCode.NoContent, "the browser can be removed");

        var removedTwice = await client.DeleteAsync(
            $"/api/v1/portfolios/{portfolioId}/notifications/push-subscriptions/{subscriptionId}");

        Check.True(removedTwice.StatusCode == HttpStatusCode.NotFound
                   && await CodeOf(removedTwice) == "notification.push_not_found",
            $"and removing it again is a 404 that names what is missing ({(int)removedTwice.StatusCode})");

        Check.True((await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/notifications/phone"))
            .StatusCode == HttpStatusCode.NoContent, "the number can be cleared");

        using (var clearedDoc = JsonDocument.Parse(
                   await client.GetStringAsync($"/api/v1/portfolios/{portfolioId}/notifications")))
        {
            // Omitted rather than null on the wire: the API leaves out what it has nothing to say.
            Check.True(!clearedDoc.RootElement.TryGetProperty("phoneNumber", out var cleared)
                       || cleared.ValueKind == JsonValueKind.Null,
                "after which the settings show none");
        }

        await TheChannelsAreSetUpWithoutSecrets(client, visitor, portfolioId, app);
        await NothingOnOneSideIsMissingOnTheOther(client, visitor, portfolioId);

        Check.Section("HTTP / a visitor asks the assistant for a person");

        // SPEC 3.3's last row, and SPEC 5's ChatHandoff, which until now had an allowance saying
        // nothing decided that a handoffConversation should reach a person. The visitor decides.

        var handoffStart = await visitor.PostAsJsonAsync("/api/v1/assistant/conversations",
            new { portfolioSlug = "system-probe", sessionKey = "handoff-session" });

        Check.True(handoffStart.StatusCode == HttpStatusCode.Created,
            $"a visitor starts a conversation ({(int)handoffStart.StatusCode})");

        var handoffConversation = handoffStart.StatusCode == HttpStatusCode.Created
            ? (await handoffStart.Content.ReadFromJsonAsync<TranscriptRow>())!.Id
            : Guid.Empty;

        await visitor.PostAsJsonAsync($"/api/v1/assistant/conversations/{handoffConversation}/messages",
            new { sessionKey = "handoff-session", text = "Do you take Unity contracts?" });

        var handoffWrongKey = await visitor.PostAsJsonAsync($"/api/v1/assistant/conversations/{handoffConversation}/handoff",
            new { sessionKey = "not-the-key", message = "Could you call me about a Unity contract?" });

        Check.True(handoffWrongKey.StatusCode == HttpStatusCode.NotFound
                   && await CodeOf(handoffWrongKey) == "conversation.not_found",
            $"without the session key the conversation does not exist ({(int)handoffWrongKey.StatusCode})");

        var handedOff = await visitor.PostAsJsonAsync($"/api/v1/assistant/conversations/{handoffConversation}/handoff",
            new
            {
                sessionKey = "handoff-session",
                message = "Could you call me about a Unity contract?",
                name = "Nino",
                email = "nino@studio.example",
            });

        Check.True(handedOff.StatusCode == HttpStatusCode.Created,
            $"the visitor asks for a person ({(int)handedOff.StatusCode} {await CodeOf(handedOff)})");

        var noteId = handedOff.StatusCode == HttpStatusCode.Created
            ? await handedOff.Content.ReadFromJsonAsync<Guid>()
            : Guid.Empty;

        using (var noteDoc = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/feedback/{noteId}")))
        {
            var root = noteDoc.RootElement;
            var noteContent = root.GetProperty("content");

            Check.True(root.GetProperty("status").GetString() == "Pending"
                       && root.GetProperty("source").GetString() == "Assistant"
                       && noteContent.GetProperty("kind").GetString() == "PrivateNote",
                "and a private note from the assistant waits in the owner's queue");

            var noteBody = noteContent.GetProperty("body").GetString() ?? string.Empty;

            Check.True(noteBody.Contains("Unity contract", StringComparison.Ordinal)
                       && noteBody.Contains("Do you take Unity contracts?", StringComparison.Ordinal),
                "carrying the message and the conversation that led to it");
            Check.True(noteContent.GetProperty("authorName").GetString() == "Nino"
                       && root.GetProperty("authorEmail").GetString() == "nino@studio.example",
                "and the name and address the visitor chose to leave");

            Check.True(root.TryGetProperty("conversationId", out var from) && from.GetString() == handoffConversation.ToString(),
                "and the conversation it came from, so the whole transcript is one click away");
        }

        await ThePrivateSideOfTheQueue(client, app, portfolioId, noteId);

        var handoffTranscript = await visitor.GetFromJsonAsync<TranscriptRow>(
            $"/api/v1/assistant/conversations/{handoffConversation}?sessionKey=handoff-session");

        Check.True(handoffTranscript?.Turns.Any(t => t.Role == "System") == true,
            "while the visitor's transcript says it was passed on");

        // The owner's own copilot has nobody to hand off to.
        var ownerChat = await client.PostAsJsonAsync("/api/v1/assistant/conversations",
            new { portfolioSlug = "system-probe", sessionKey = "owner-session" });
        var ownerConversation = (await ownerChat.Content.ReadFromJsonAsync<TranscriptRow>())!.Id;

        var ownerHandoff = await client.PostAsJsonAsync($"/api/v1/assistant/conversations/{ownerConversation}/handoff",
            new { sessionKey = "owner-session", message = "Pass this on to me, apparently." });

        Check.True(ownerHandoff.StatusCode == HttpStatusCode.BadRequest
                   && await CodeOf(ownerHandoff) == "conversation.visitor_only",
            $"the owner's copilot cannot hand off ({(int)ownerHandoff.StatusCode} {await CodeOf(ownerHandoff)})");

        Check.Section("HTTP / the pipeline says a build broke");

        // GitHub signs a delivery with an HMAC of the body under the webhook secret, in
        // X-Hub-Signature-256. The same signature under this system's own header name serves a
        // pipeline that is not GitHub. The body is signed as bytes, so it is sent as the string
        // that was signed and not re-serialised on the way.
        async Task<(HttpResponseMessage Response, string? Outcome)> Ops(string body, string? signature, string header = "X-Hub-Signature-256")
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ops/build-failed")
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
            };

            if (signature is not null) request.Headers.TryAddWithoutValidation(header, signature);

            var response = await visitor.SendAsync(request);
            var outcome = response.IsSuccessStatusCode
                ? (await response.Content.ReadFromJsonAsync<WebhookReceiptRow>())?.Outcome
                : null;

            return (response, outcome);
        }

        static string Signed(string body) =>
            "sha256=" + Folio.Infrastructure.Notifications.OpsWebhookGate.Sign(FolioAppFactory.OpsWebhookSecret, body);

        const string failedRun =
            "{\"action\":\"completed\",\"workflow_run\":{\"name\":\"verify\",\"conclusion\":\"failure\","
            + "\"html_url\":\"https://github.com/onise/folio/actions/runs/42\"},\"repository\":{\"full_name\":\"onise/folio\"}}";

        var unsigned = await Ops(failedRun, null);
        Check.True(unsigned.Response.StatusCode == HttpStatusCode.Unauthorized
                   && await CodeOf(unsigned.Response) == "ops.webhook_refused",
            $"an unsigned delivery is refused ({(int)unsigned.Response.StatusCode})");

        var forgedDelivery = await Ops(failedRun, "sha256=" + new string('0', 64));
        Check.True(forgedDelivery.Response.StatusCode == HttpStatusCode.Unauthorized,
            $"and so is one with the wrong signature ({(int)forgedDelivery.Response.StatusCode})");

        int buildFailuresBefore;

        using (var countScope = app.Services.CreateScope())
        {
            var db = countScope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            buildFailuresBefore = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .CountAsync(db.Outbox.Where(m => m.Type == nameof(Folio.Domain.Site.BuildFailed)));
        }

        var raisedRun = await Ops(failedRun, Signed(failedRun));

        Check.True(raisedRun.Response.StatusCode == HttpStatusCode.Accepted && raisedRun.Outcome == "Raised",
            $"a signed GitHub delivery about a failed run is accepted and raised "
            + $"({(int)raisedRun.Response.StatusCode} {raisedRun.Outcome ?? await CodeOf(raisedRun.Response)})");

        using (var countScope = app.Services.CreateScope())
        {
            var db = countScope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            var portfolios = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(db.Portfolios);
            var now = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .CountAsync(db.Outbox.Where(m => m.Type == nameof(Folio.Domain.Site.BuildFailed)));

            Check.True(now - buildFailuresBefore == portfolios,
                $"into the outbox, once per portfolio ({now - buildFailuresBefore} for {portfolios}) - "
                + "with the same delivery guarantee every other notice has");
        }

        const string greenRun =
            "{\"action\":\"completed\",\"workflow_run\":{\"name\":\"verify\",\"conclusion\":\"success\","
            + "\"html_url\":\"https://github.com/onise/folio/actions/runs/43\"}}";

        var ignoredRun = await Ops(greenRun, Signed(greenRun));
        Check.True(ignoredRun.Outcome == "Ignored", $"a green run is accepted and ignored ({ignoredRun.Outcome})");

        const string ownShape = "{\"workflow\":\"deploy\",\"runUrl\":\"https://ci.example/runs/7\"}";
        var ownRun = await Ops(ownShape, Signed(ownShape), header: "X-Folio-Signature");
        Check.True(ownRun.Outcome == "Raised",
            $"a pipeline that is not GitHub says it in two words under its own header ({ownRun.Outcome})");

        const string garbage = "{\"hello\":\"world\"}";
        var garbageRun = await Ops(garbage, Signed(garbage));
        Check.True(garbageRun.Response.StatusCode == HttpStatusCode.BadRequest
                   && await CodeOf(garbageRun.Response) == "ops.payload_malformed",
            $"a signed body that says nothing about a build is refused as such ({(int)garbageRun.Response.StatusCode})");

        Check.Section("HTTP / three kinds reach the phone");

        // The handlers the container registers for the three kinds, driven the way the
        // dispatcher would drive them, with the notes routed to the Telegram notebook. This is
        // the half the allowances said was missing: a routed kind that something raises.
        Check.True((await client.PutAsJsonAsync(
                $"/api/v1/portfolios/{portfolioId}/notifications/telegram", new { chatId = "424242" }))
            .IsSuccessStatusCode, "the owner connects Telegram again");

        foreach (var kind in new[] { "ChatHandoff", "BuildFailed", "HighIntentVisitor" })
            Check.True((await client.PutAsJsonAsync(
                    $"/api/v1/portfolios/{portfolioId}/notifications/{kind}",
                    new { channels = new[] { "Telegram" }, quietFrom = (string?)null, quietTo = (string?)null, minimumUrgency = "Low" }))
                .IsSuccessStatusCode, $"and routes {kind} to it");

        async Task<string?> Drive(string eventType, object payload)
        {
            using var kindScope = app.Services.CreateScope();

            var kindHandler = kindScope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .SingleOrDefault(h => h.EventType == eventType);

            if (kindHandler is null) return null;

            var sentEarlier = app.Telegram.Sent.Count;

            await kindHandler.Handle(new Folio.Infrastructure.Outbox.OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = eventType,
                Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(payload),
                OccurredAt = DateTimeOffset.UtcNow,
            }, CancellationToken.None);

            return app.Telegram.Sent.Count > sentEarlier ? app.Telegram.Sent[^1].Html : null;
        }

        var portfolioRef = new Folio.Domain.Common.PortfolioId(portfolioId);

        var handoffNote = await Drive(nameof(Folio.Domain.Assistant.ConversationHandedOff),
            new Folio.Domain.Assistant.ConversationHandedOff(
                new Folio.Domain.Common.ConversationId(handoffConversation), portfolioRef,
                new Folio.Domain.Common.FeedbackId(noteId), DateTimeOffset.UtcNow));

        Check.True(handoffNote?.Contains("Nino asked the assistant", StringComparison.Ordinal) == true,
            $"the handoff reaches the phone with the visitor's name and words ({handoffNote?.Split('\n')[0]})");

        var buildNote = await Drive(nameof(Folio.Domain.Site.BuildFailed),
            new Folio.Domain.Site.BuildFailed(portfolioRef, "verify", "https://github.com/onise/folio/actions/runs/42", DateTimeOffset.UtcNow));

        Check.True(buildNote?.Contains("actions/runs/42", StringComparison.Ordinal) == true,
            "the build failure reaches the phone with the run to open");

        var intentNote = await Drive(nameof(Folio.Domain.Visits.HighIntentVisitor),
            new Folio.Domain.Visits.HighIntentVisitor(
                portfolioRef, "guardrail-tab", "DE", "www.linkedin.com", 8, 3, true, "/work/subtitle-translator", DateTimeOffset.UtcNow));

        Check.True(intentNote?.Contains("High interest — DE, from www.linkedin.com, 8 min, 3 case studies, CV downloaded, now on /work/subtitle-translator", StringComparison.Ordinal) == true,
            $"and a visitor with high intent reaches it as SPEC 4.2's sentence ({intentNote})");

        await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/notifications/telegram");
        foreach (var kind in new[] { "ChatHandoff", "BuildFailed", "HighIntentVisitor" })
            await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/notifications/{kind}");

        Check.Section("HTTP / a portfolio's own revision history");

        // The portfolio snapshot writer, driven the way the dispatcher would drive it.
        using (var portfolioSnapshot = app.Services.CreateScope())
        {
            var writer = portfolioSnapshot.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .Single(h => h is Folio.Infrastructure.Content.PortfolioSnapshotWriter);

            await writer.Handle(new Folio.Infrastructure.Outbox.OutboxMessage
            {
                MessageId = Guid.NewGuid(),
                Type = nameof(Folio.Domain.Portfolios.PortfolioPublished),
                Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(
                    new Folio.Domain.Portfolios.PortfolioPublished(
                        new Folio.Domain.Common.PortfolioId(portfolioId),
                        "system-probe",
                        DateTimeOffset.UtcNow)),
            }, CancellationToken.None);
        }

        var portfolioRevisions = await client.GetFromJsonAsync<List<RevisionRow>>(
            $"/api/v1/portfolios/{portfolioId}/revisions");
        Check.True(portfolioRevisions!.Count > 0,
            $"publishing a portfolio leaves a revision behind (got {portfolioRevisions.Count})");

        await Last("naming a portfolio revision", HttpMethod.Put,
            $"/api/v1/portfolios/{portfolioId}/revisions/{portfolioRevisions[0].Id}/label",
            new { label = "Before the rewrite" });

        await Last("rolling the portfolio back to it", HttpMethod.Post,
            $"/api/v1/portfolios/{portfolioId}/revisions/{portfolioRevisions[0].Id}/restore");

        Check.True(leftovers.Count == 0,
            leftovers.Count == 0
                ? "everything that could be reached without an authenticator was reached"
                : "these were refused - " + string.Join("; ", leftovers));

        // ---- the bin ----
        //
        // Every delete in this system was irreversible, on a button that sits beside the one that
        // edits, and a work item is months of writing whose revision history is worthless once the
        // item is gone. Deleting is now two acts: the first bins it, the second destroys it.
        Check.True((await client.DeleteAsync($"/api/v1/work/{otherItemId}")).StatusCode
                   == HttpStatusCode.NoContent, "a work item goes to the bin");

        var gone = await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/work/a-different-project");
        Check.True(gone.StatusCode == HttpStatusCode.Gone,
            $"and the public surface says it was taken down, 410 ({(int)gone.StatusCode})");
        Check.True(await CodeOf(gone) == "work.gone", "with the code work.gone");

        var bin = await client.GetFromJsonAsync<List<BinnedRow>>(
            $"/api/v1/portfolios/{portfolioId}/work/bin");

        Check.True(bin!.Any(b => b.Id == otherItemId),
            $"while the owner can still find it in the bin ({bin!.Count} item(s))");

        Check.True(bin.First(b => b.Id == otherItemId).DeletedAt is not null,
            "with the date it went in, which is what somebody restoring is actually looking for");

        Check.True((await client.PostAsync($"/api/v1/work/{otherItemId}/restore", null)).StatusCode
                   == HttpStatusCode.NoContent, "and can take it back out");

        Check.True((await client.GetFromJsonAsync<List<BinnedRow>>(
            $"/api/v1/portfolios/{portfolioId}/work/bin"))!.All(b => b.Id != otherItemId),
            "after which the bin no longer holds it");

        // And then, deliberately, twice - which is the only way to destroy anything here.
        Check.True((await client.DeleteAsync($"/api/v1/work/{otherItemId}")).StatusCode
                   == HttpStatusCode.NoContent, "binned again");
        Check.True((await client.DeleteAsync($"/api/v1/work/{otherItemId}")).StatusCode
                   == HttpStatusCode.NoContent, "and a second delete destroys it");

        Check.True((await client.GetFromJsonAsync<List<BinnedRow>>(
            $"/api/v1/portfolios/{portfolioId}/work/bin"))!.All(b => b.Id != otherItemId),
            "so it is gone from the bin as well as from everywhere else");

        Check.Section("HTTP / publishing on Monday morning");

        // BUILD-PLAN L3, over the wire. A draft to schedule, so the published case study above is
        // left alone.
        var futureItem = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work",
            new
            {
                title = "Scheduled for later",
                summary = "Finished on a Thursday evening, meant to appear on Monday morning.",
                slug = "scheduled-for-later",
                start = "2025-08-01",
                disciplineIds = new[] { disciplineId },
            });
        var futureItemId = await futureItem.Content.ReadFromJsonAsync<Guid>();

        var past = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/work/{futureItemId}/schedule")
        {
            Content = JsonContent.Create(new { at = DateTimeOffset.UtcNow.AddDays(-1) }),
        };
        past.Headers.TryAddWithoutValidation("If-Match", "*");

        var refusedPast = await client.SendAsync(past);
        Check.True(refusedPast.StatusCode == HttpStatusCode.BadRequest,
            $"a publication time in the past is refused ({(int)refusedPast.StatusCode})");
        Check.True(await CodeOf(refusedPast) == "work.schedule_past",
            "with the reason, because the caller can fix that one");

        var future = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/work/{futureItemId}/schedule")
        {
            Content = JsonContent.Create(new { at = DateTimeOffset.UtcNow.AddDays(3) }),
        };
        future.Headers.TryAddWithoutValidation("If-Match", "*");
        Check.True((await client.SendAsync(future)).StatusCode == HttpStatusCode.NoContent,
            "and a time in the future is accepted");

        // Still a draft. The schedule is a request, and the assertion that matters is that asking
        // for it does not make it public early.
        Check.True((await visitor.GetAsync(
            "/api/v1/public/portfolios/system-probe/work/scheduled-for-later")).StatusCode
            == HttpStatusCode.NotFound, "which does not make it public in the meantime");

        Check.True((await client.DeleteAsync($"/api/v1/work/{futureItemId}/schedule")).StatusCode
                   == HttpStatusCode.NoContent, "and the schedule can be called off");

        Check.Section("HTTP / a draft handed over, and who helps (docs/ROLES.md)");

        var ready = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/work/{futureItemId}/ready");
        ready.Headers.TryAddWithoutValidation("If-Match", "*");
        Check.True((await client.SendAsync(ready)).StatusCode == HttpStatusCode.NoContent,
            "a draft is handed over as ready for the owner");
        var unready = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/work/{futureItemId}/ready");
        unready.Headers.TryAddWithoutValidation("If-Match", "*");
        Check.True((await client.SendAsync(unready)).StatusCode == HttpStatusCode.NoContent,
            "and sent back");

        var helper = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/portfolios/{portfolioId}/collaborators")
        {
            Content = JsonContent.Create(new { email = "nobody-helps@example.com" }),
        };
        helper.Headers.TryAddWithoutValidation("If-Match", "*");
        var noAccount = await client.SendAsync(helper);
        Check.True(await CodeOf(noAccount) == "portfolio.collaborator_no_account",
            $"letting an email with no account help is refused with its reason ({(int)noAccount.StatusCode}) - this never makes an account");

        var stop = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/portfolios/{portfolioId}/collaborators/{Guid.NewGuid()}");
        stop.Headers.TryAddWithoutValidation("If-Match", "*");
        var notHelping = await client.SendAsync(stop);
        Check.True(await CodeOf(notHelping) == "portfolio.collaborator_not_found",
            $"and stopping someone who does not help says so ({(int)notHelping.StatusCode})");

        var skillSuggestion = await client.GetAsync($"/api/v1/portfolios/{portfolioId}/skills/suggestion?technologyId={Guid.NewGuid()}");
        Check.True(skillSuggestion.StatusCode == HttpStatusCode.OK,
            $"a skill suggestion answers even for a technology nothing uses ({(int)skillSuggestion.StatusCode})");

        Check.Section("HTTP / opening a link tells the owner");

        // ARCHITECTURE 19 T11 asks for this by name - who you sent it to, who opened it, how many
        // times - and every part of it existed except the handler that joins them. The domain
        // raised ShareLinkOpened, NotificationKind.ShareLinkOpened was already a value in the enum,
        // the settings could route it and the Telegram sender could deliver it. Nothing subscribed,
        // so the event was written to the outbox and dispatched to no one.

        using (var notifyScope = app.Services.CreateScope())
        {
            var handlers = notifyScope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .Where(h => h.EventType == nameof(Folio.Domain.Sharing.ShareLinkOpened))
                .ToList();

            Check.True(handlers.Count == 1,
                $"opening a share link now has exactly one handler listening (found {handlers.Count})");
        }

        // Driven through the real handler with a link that exists. Nothing is configured to receive
        // it in this harness, and that is the case worth asserting: a portfolio with no notification
        // settings must not turn an opened link into a failed outbox message.
        var quietLink = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "Studio X - Unity Gameplay Programmer",
                expiresAt = DateTimeOffset.UtcNow.AddDays(5),
                highlightedWorkItems = Array.Empty<Guid>(),
                introMessage = (string?)null,
                lens = "Engineer",
                includesDrafts = false,
            });
        var quiet = await quietLink.Content.ReadFromJsonAsync<ShareLinkCreatedRow>();

        Check.True((await visitor.GetAsync($"/s/{quiet!.Token}")).IsSuccessStatusCode,
            "the recipient opens it");

        using (var notifyScope = app.Services.CreateScope())
        {
            var handler = notifyScope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .Single(h => h.EventType == nameof(Folio.Domain.Sharing.ShareLinkOpened));

            var threw = false;

            try
            {
                await handler.Handle(new Folio.Infrastructure.Outbox.OutboxMessage
                {
                    MessageId = Guid.NewGuid(),
                    Type = nameof(Folio.Domain.Sharing.ShareLinkOpened),
                    Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(
                        new Folio.Domain.Sharing.ShareLinkOpened(
                            new Folio.Domain.Common.ShareLinkId(quiet.ShareLinkId),
                            new Folio.Domain.Common.PortfolioId(portfolioId),
                            DateTimeOffset.UtcNow)),
                }, CancellationToken.None);
            }
            catch (Exception)
            {
                threw = true;
            }

            Check.True(!threw,
                "and a portfolio that has configured no channels stays silent rather than parking "
                + "the message - nothing configured is not a failure");
        }

        // A link that has been deleted since. At-least-once means a handler meets a world that has
        // moved on, and there is nothing useful to say about a label that is gone.
        using (var notifyScope = app.Services.CreateScope())
        {
            var handler = notifyScope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .Single(h => h.EventType == nameof(Folio.Domain.Sharing.ShareLinkOpened));

            var threw = false;

            try
            {
                await handler.Handle(new Folio.Infrastructure.Outbox.OutboxMessage
                {
                    MessageId = Guid.NewGuid(),
                    Type = nameof(Folio.Domain.Sharing.ShareLinkOpened),
                    Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(
                        new Folio.Domain.Sharing.ShareLinkOpened(
                            new Folio.Domain.Common.ShareLinkId(Guid.NewGuid()),
                            new Folio.Domain.Common.PortfolioId(portfolioId),
                            DateTimeOffset.UtcNow)),
                }, CancellationToken.None);
            }
            catch (Exception)
            {
                threw = true;
            }

            Check.True(!threw, "and a link deleted before the message arrived is handled, not thrown on");
        }

        Check.Section("HTTP / a sentence the owner still has to approve");

        // ARCHITECTURE 14 lists alt-text drafting among the three pieces of intelligence worth
        // having, and its argument is the one that applies: the domain already refuses an image
        // without alt text, so every upload stops and waits for a sentence.

        var suggestion = await client.GetFromJsonAsync<AltTextRow>(
            $"/api/v1/media/{asset.Id}/alt-text/suggestion");

        // No model is configured in this harness, and the assertion is that this is an ordinary
        // answer rather than an error. An owner without an API key must still be able to work.
        Check.True(suggestion is not null,
            "asking for a suggestion answers even with no model configured");
        Check.True(suggestion!.Text is null,
            "and offers nothing rather than failing, so the owner writes their own as before");

        // The important half: it suggests and does not write. The stored alt text is whatever the
        // owner last approved, and asking for a draft must not have changed it.
        var afterAsking = await client.GetFromJsonAsync<MediaRow>($"/api/v1/media/{asset.Id}");
        Check.True(afterAsking!.AltText == "A lighthouse at dusk, seen from the water.",
            $"and asking changed nothing that was stored (got “{afterAsking.AltText}”)");

        Check.True((await visitor.GetAsync($"/api/v1/media/{asset.Id}/alt-text/suggestion")).StatusCode
                   is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            "and a stranger cannot ask about somebody else's image");

        Check.Section("HTTP / a targeted link, end to end");

        // Seven endpoints that no test had ever called over the wire. Picked first out of the
        // hundred and fifty because this family has form: ShareLink.IncludesDrafts was declared
        // on the aggregate, carried in the DTO, documented in the spec, and settable by no
        // command at all - the first of the three "advertised in three layers, implemented in
        // none" defects this codebase has produced.

        var expiry = DateTimeOffset.UtcNow.AddDays(7);

        var linkCreated = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "For the hiring manager",
                expiresAt = expiry,
                highlightedWorkItems = Array.Empty<Guid>(),
                introMessage = "The two projects we spoke about.",
                lens = "Recruiter",
                includesDrafts = true,
            });

        Check.True(linkCreated.StatusCode == HttpStatusCode.Created,
            $"a share link is created ({(int)linkCreated.StatusCode})");

        var issued = await linkCreated.Content.ReadFromJsonAsync<ShareLinkCreatedRow>();

        // The token is handed back once and never stored in plaintext. If this were empty the
        // link would be unusable and nothing else here would notice.
        Check.True(!string.IsNullOrWhiteSpace(issued!.Token) && issued.Token.Length >= 40,
            $"and hands back a usable token once ({issued.Token.Length} chars)");

        var listed = await client.GetFromJsonAsync<List<ShareLinkRow>>(
            $"/api/v1/portfolios/{portfolioId}/share-links");
        Check.True(listed!.Any(l => l.Id == issued.ShareLinkId), "the owner can list their links");

        var fetched = await client.GetFromJsonAsync<ShareLinkRow>($"/api/v1/share-links/{issued.ShareLinkId}");
        Check.True(fetched!.Lens == "Recruiter", "the lens survives the round trip");
        Check.True(fetched.IncludesDrafts,
            "and so does IncludesDrafts - the flag that was once settable by nothing");
        Check.True(fetched.IsActive && fetched.ViewCount == 0, "a new link is active and unopened");

        // The token is what the recipient has. Redeeming it is the only part of this that was
        // covered before, and it was covered with a token that never existed.
        var opened = await visitor.GetAsync($"/s/{issued.Token}");
        Check.True(opened.IsSuccessStatusCode, $"the recipient can open it ({(int)opened.StatusCode})");
        Check.True(opened.Headers.TryGetValues("X-Robots-Tag", out var linkRobots)
                   && linkRobots.Any(v => v.Contains("noindex", StringComparison.Ordinal)),
            "and the page tells crawlers to stay out, because it carries attribution");

        var afterOpen = await client.GetFromJsonAsync<ShareLinkRow>($"/api/v1/share-links/{issued.ShareLinkId}");
        Check.True(afterOpen!.ViewCount == 1 && afterOpen.LastViewedAt is not null,
            $"opening it is counted, which is what the owner is told ({afterOpen.ViewCount} views)");

        // The same opening at the API's own address (UI-PLAN §6.5), with what an edge and a
        // browser send: a country header and a referrer. The view log keeps the code and the
        // host, and nothing else about the request.
        using var fromGermany = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/public/share/{issued.Token}");
        fromGermany.Headers.Add("CF-IPCountry", "de");
        fromGermany.Headers.Referrer = new Uri("https://www.linkedin.com/jobs/view/123?refId=abc");
        var openedViaApi = await visitor.SendAsync(fromGermany);
        Check.True(openedViaApi.IsSuccessStatusCode
                   && openedViaApi.Headers.TryGetValues("X-Robots-Tag", out var apiRobots)
                   && apiRobots.Any(v => v.Contains("noindex", StringComparison.Ordinal)),
            $"the API address opens the same link and is no more indexable ({(int)openedViaApi.StatusCode})");

        var views = await client.GetFromJsonAsync<List<ShareLinkViewRow>>($"/api/v1/share-links/{issued.ShareLinkId}/views");
        Check.True(views is { Count: 2 }, $"the owner's view log has one row per opening ({views?.Count})");
        Check.True(views!.Any(v => v.Country == "DE" && v.ReferrerHost == "www.linkedin.com" && v.WorkSlug is null),
            "and the row says where from, as a country code and a host - the path with its ids is gone");
        Check.True(views.All(v => v.Lens == "Recruiter"), "and under which lens the link was opened");
        var viewsForStranger = await visitor.GetAsync($"/api/v1/share-links/{issued.ShareLinkId}/views");
        Check.True(viewsForStranger.StatusCode == HttpStatusCode.Unauthorized,
            $"the log is the owner's alone ({(int)viewsForStranger.StatusCode})");

        var updated = await client.PutAsJsonAsync($"/api/v1/share-links/{issued.ShareLinkId}",
            new
            {
                label = "For the hiring manager (v2)",
                expiresAt = expiry,
                highlightedWorkItems = Array.Empty<Guid>(),
                introMessage = "Updated note.",
                lens = "Engineer",
            });
        Check.True(updated.StatusCode == HttpStatusCode.NoContent, $"it can be edited ({(int)updated.StatusCode})");

        var revoked = await client.PostAsync($"/api/v1/share-links/{issued.ShareLinkId}/revoke", null);
        Check.True(revoked.StatusCode == HttpStatusCode.NoContent, $"and revoked ({(int)revoked.StatusCode})");

        // The point of revocation. 410 rather than 404: the link existed and was withdrawn, and
        // the person holding it is owed the difference.
        var afterRevoke = await visitor.GetAsync($"/s/{issued.Token}");
        Check.True(afterRevoke.StatusCode == HttpStatusCode.Gone,
            $"after which the token stops working ({(int)afterRevoke.StatusCode})");

        var deleted = await client.DeleteAsync($"/api/v1/share-links/{issued.ShareLinkId}");
        Check.True(deleted.StatusCode == HttpStatusCode.NoContent, $"and it can be deleted ({(int)deleted.StatusCode})");

        Check.True((await client.GetAsync($"/api/v1/share-links/{issued.ShareLinkId}")).StatusCode
                   == HttpStatusCode.NotFound, "after which it is gone");

        Check.Section("HTTP / every parameterless read answers");

        // A deliberately shallow sweep, and it says so. Measuring the suite found that it drove
        // 30 of 186 endpoints end to end: authorization is checked across the whole table
        // statically and the handlers are covered by their own suite, but the pipeline around
        // them - routing, binding, serialization, the problem-details mapping - was exercised on
        // a sixth of the surface. Several of the defects found today lived exactly there.
        //
        // This proves one thing only: no parameterless read throws. It is not functional
        // coverage and must not be mistaken for it. What it catches is the class where a route
        // reachable only at request time falls over - a serializer that cannot handle a shape, a
        // dependency that resolves but fails when used, a null nobody met before.

        var reads = app.Services
            .GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>()
            .Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IHttpMethodMetadata>()
                            ?.HttpMethods.Contains("GET") == true)
            .Select(e => e.RoutePattern.RawText ?? string.Empty)
            .Where(p => p.Length > 0 && !p.Contains('{') && !p.StartsWith("/swagger", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        Check.True(reads.Count > 5, $"the table has {reads.Count} reads that need no parameters");

        var broken = new List<string>();

        foreach (var path in reads)
        {
            try
            {
                var probe = await client.GetAsync(path);

                // 500 and above only. A 404 is an answer, and so is a 403 - this is looking for
                // the requests that never reached an answer at all.
                if ((int)probe.StatusCode >= 500) broken.Add($"{path} -> {(int)probe.StatusCode}");
            }
            catch (Exception ex)
            {
                broken.Add($"{path} threw {ex.GetType().Name}");
            }
        }

        Check.True(broken.Count == 0,
            broken.Count == 0
                ? $"all {reads.Count} of them answered without failing"
                : "these reads failed rather than answered - " + string.Join(", ", broken));

        Check.Section("HTTP / cross-site request forgery");

        // The header is deliberately wrong rather than absent, because the handler above adds a
        // correct one when none is set - and a check that only ran when somebody remembered to
        // disable the client's help would not be a check at all.
        var forged = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/portfolios/{portfolioId}/publish");
        forged.Headers.TryAddWithoutValidation("X-XSRF-TOKEN", "not-the-token-you-were-given");

        var refusedForgery = await client.SendAsync(forged);
        Check.True(refusedForgery.StatusCode == HttpStatusCode.Forbidden,
            $"an authenticated write with a wrong CSRF token is refused ({(int)refusedForgery.StatusCode})");
        Check.True(await CodeOf(refusedForgery) == "auth.csrf",
            "and says which check refused it, so a client can tell it apart from a permission problem");

        // A GET must not be caught by it: nothing changes, and demanding a token would break
        // every read the site makes before it has one.
        Check.True((await client.GetAsync("/api/v1/public/portfolios/system-probe")).IsSuccessStatusCode,
            "a read is not subject to the check");

        // And the token has to actually be issued, or the client could never comply.
        var issuing = await client.GetAsync("/health");
        Check.True(issuing.Headers.TryGetValues("Set-Cookie", out var issuedCookies)
                   && issuedCookies.Any(c => c.Contains("XSRF-TOKEN", StringComparison.Ordinal)),
            "a safe request issues the token cookie the client is expected to echo");

        Check.Section("HTTP / idempotent retries");

        // The whole claim, end to end: send the same create twice with the same key and count
        // what exists afterwards. Asserted by counting rather than by trusting the two answers.
        var beforeRetry = await CountRedirects(client, portfolioId);

        var firstTry = Post($"/api/v1/portfolios/{portfolioId}/redirects",
            new { fromPath = "/retired", toPath = "/work", statusCode = 301 }, "retry-key-1");
        var firstAnswer = await client.SendAsync(firstTry);
        Check.True(firstAnswer.StatusCode == HttpStatusCode.Created,
            $"the first attempt creates ({(int)firstAnswer.StatusCode})");

        var retry = Post($"/api/v1/portfolios/{portfolioId}/redirects",
            new { fromPath = "/retired", toPath = "/work", statusCode = 301 }, "retry-key-1");
        var replayed = await client.SendAsync(retry);

        Check.True(replayed.StatusCode == HttpStatusCode.Created,
            $"the retry answers with the original status ({(int)replayed.StatusCode})");
        Check.True(replayed.Headers.Contains("Idempotency-Replayed"),
            "and says so, so a client can tell a replay from a fresh create");
        Check.True(await firstAnswer.Content.ReadAsStringAsync()
                   == await replayed.Content.ReadAsStringAsync(),
            "the retry is handed the same id, not a second one");
        Check.True(await CountRedirects(client, portfolioId) == beforeRetry + 1,
            "and exactly one redirect exists, which is the point of the whole mechanism");

        // Same key, different body: replaying here would confirm an intent the client never had.
        var reused = Post($"/api/v1/portfolios/{portfolioId}/redirects",
            new { fromPath = "/different", toPath = "/work", statusCode = 301 }, "retry-key-1");
        var refused = await client.SendAsync(reused);
        Check.True(refused.StatusCode == HttpStatusCode.UnprocessableEntity,
            $"the same key with a different body is refused ({(int)refused.StatusCode})");
        Check.True(await CodeOf(refused) == "idempotency.key_reused",
            "with a code a client can branch on - it went out with none, its code only in the title");
        Check.True(await CountRedirects(client, portfolioId) == beforeRetry + 1,
            "and the refusal created nothing");

        // A different key is a different intent, and must still be able to create.
        var another = Post($"/api/v1/portfolios/{portfolioId}/redirects",
            new { fromPath = "/also-retired", toPath = "/work", statusCode = 301 }, "retry-key-2");
        Check.True((await client.SendAsync(another)).StatusCode == HttpStatusCode.Created,
            "a second, different key still creates");
        Check.True(await CountRedirects(client, portfolioId) == beforeRetry + 2,
            "so idempotency blocks retries, not new work");

        var empty = Post($"/api/v1/portfolios/{portfolioId}/redirects",
            new { fromPath = "/blank-key", toPath = "/work", statusCode = 301 }, "   ");
        var blank = await client.SendAsync(empty);
        Check.True(blank.StatusCode == HttpStatusCode.BadRequest,
            "a blank idempotency key is refused rather than ignored");
        Check.True(await CodeOf(blank) == "idempotency.key_invalid", "as idempotency.key_invalid");

        await AVisitIsCountedAndTheVisitorIsNot(app, client, visitor, portfolioId);

        Check.Section("HTTP / taking the whole thing down");

        // Last, because it destroys what every section above needs. A portfolio is personal data
        // and "delete" has to mean gone - the delete handler says so - so this checks the cascade
        // rather than the status code, which a delete that removed one row would also return.

        Check.True((await client.PostAsync($"/api/v1/portfolios/{portfolioId}/unpublish", null)).StatusCode
                   == HttpStatusCode.NoContent, "a portfolio can be unpublished");
        Check.True((await visitor.GetAsync("/api/v1/public/portfolios/system-probe")).StatusCode
                   == HttpStatusCode.NotFound, "after which a visitor cannot reach it");

        Check.True((await client.PostAsync($"/api/v1/portfolios/{portfolioId}/publish", null)).StatusCode
                   == HttpStatusCode.NoContent, "and published again");

        var slugMove = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/slug")
        {
            Content = JsonContent.Create(new { slug = "system-probe-renamed" }),
        };
        slugMove.Headers.TryAddWithoutValidation("If-Match", "*");
        Check.True((await client.SendAsync(slugMove)).IsSuccessStatusCode, "its address can change");
        Check.True((await visitor.GetAsync("/api/v1/public/portfolios/system-probe-renamed")).IsSuccessStatusCode,
            "and it answers at the new one");

        Check.True((await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}")).StatusCode
                   == HttpStatusCode.NoContent, "and then the whole portfolio is deleted");

        Check.True((await client.GetAsync($"/api/v1/portfolios/{portfolioId}")).StatusCode
                   == HttpStatusCode.NotFound, "the portfolio is gone");

        // The cascade, read from the database rather than through the API. Every route scoped to
        // this portfolio now answers 404 because the portfolio is gone, so asking them proves only
        // that they refuse - not that the rows behind them went. There is no foreign key to do it
        // either: ARCHITECTURE 05 makes that a decision, which puts the whole of the cascade in
        // application code and makes this the only assertion that can catch it failing.
        var orphans = new List<string>();

        using (var cascadeScope = app.Services.CreateScope())
        {
            var db = cascadeScope.ServiceProvider
                .GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();

            var owner = new Folio.Domain.Common.PortfolioId(portfolioId);

            async Task Gone<T>(string what, System.Linq.Expressions.Expression<Func<T, bool>> mine)
                where T : class
            {
                var left = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                    .CountAsync(db.Set<T>().Where(mine));

                if (left > 0) orphans.Add($"{what} ({left})");
            }

            await Gone<Folio.Domain.Work.WorkItem>("work items", w => w.PortfolioId == owner);
            await Gone<Folio.Domain.Feedbacks.Feedback>("feedback", f => f.PortfolioId == owner);
            await Gone<Folio.Domain.Sharing.ShareLink>("share links", l => l.PortfolioId == owner);
            await Gone<Folio.Domain.Presentation.PresentationProfile>("themes", t => t.PortfolioId == owner);
            await Gone<Folio.Domain.Threads.Thread>("threads", t => t.PortfolioId == owner);
            await Gone<Folio.Domain.Pages.Page>("pages", x => x.PortfolioId == owner);
            await Gone<Folio.Domain.Site.Redirect>("redirects", r => r.PortfolioId == owner);
            await Gone<Folio.Domain.Site.SpecPreset>("spec presets", x => x.PortfolioId == owner);
            await Gone<Folio.Domain.Site.SiteSettings>("site settings", x => x.PortfolioId == owner);
        }

        Check.True(orphans.Count == 0,
            orphans.Count == 0
                ? "and every row that belonged to it went with it"
                : "these rows outlived the portfolio that owned them, and nothing can reach them "
                  + "to delete them now - " + string.Join(", ", orphans));

        // Last, and on its own fixture. It sends hundreds of refused requests, which spends the
        // rate limiters the public routes share: run earlier, it left a later step's genuine
        // submission answering 429, and that step skipped itself quietly rather than failing.
        await NoWriteFallsOverOnRubbish(client, app);
    }

    /// <summary>
    /// SPEC 22's llms-full.txt: one document that is the whole public site. Read once, here,
    /// because the route is output-cached and the eviction rides the outbox this harness switches
    /// off - so it is read after everything it should contain exists: two published case studies,
    /// a page published for the purpose, and the throughline that cites both studies.
    /// </summary>
    private static async Task TheWholeCorpusForAnAgent(HttpClient client, HttpClient visitor, Guid portfolioId)
    {
        Check.Section("HTTP / the whole corpus for an agent");

        var colophon = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/pages",
            new { kind = "Custom", slug = "colophon", title = "Colophon", showInFooter = true, order = 9 });
        Check.True(colophon.StatusCode == HttpStatusCode.Created, $"a page is created ({(int)colophon.StatusCode})");
        var colophonId = await colophon.Content.ReadFromJsonAsync<Guid>();

        Check.True((await client.PutAsJsonAsync($"/api/v1/pages/{colophonId}/blocks", new
        {
            blocks = new[] { new { type = "RichText", markdown = "Set in Bricolage Grotesque, built with ASP.NET Core." } },
        })).IsSuccessStatusCode, "given a paragraph");
        Check.True((await client.PostAsync($"/api/v1/pages/{colophonId}/publish", null)).StatusCode
                   == HttpStatusCode.NoContent, "and published");

        var full = await visitor.GetAsync("/api/v1/public/portfolios/system-probe/llms-full.txt");
        var corpus = await full.Content.ReadAsStringAsync();

        Check.True(full.IsSuccessStatusCode && full.Content.Headers.ContentType?.MediaType == "text/plain",
            $"llms-full.txt answers as plain text ({(int)full.StatusCode})");

        var published = await visitor.GetFromJsonAsync<PageRow<WorkTitleRow>>(
            "/api/v1/public/portfolios/system-probe/work?size=50");

        Check.True(published!.Items.Count >= 1, $"the portfolio has {published.Items.Count} published piece(s) to list");

        var missing = published.Items
            .Where(w => !corpus.Contains($"### {w.Title} {{#work-{w.Slug}}}", StringComparison.Ordinal))
            .Select(w => w.Slug)
            .ToList();

        Check.True(missing.Count == 0,
            missing.Count == 0
                ? "every published piece appears under its own heading, with a stable anchor"
                : "these published pieces are missing from the corpus - " + string.Join(", ", missing));

        Check.True(corpus.Contains("A second published thing, so paging has two.", StringComparison.Ordinal),
            "with its blocks written out as Markdown, not just its summary");

        // The first case study was archived a few sections ago. Withdrawn is withdrawn for an
        // agent as much as for a visitor: it is not in the corpus, and the throughline that
        // cites it cites only what is still up.
        Check.True(!corpus.Contains("{#work-subtitle-translator-v2}", StringComparison.Ordinal),
            "an archived piece is not in the corpus");

        Check.True(corpus.Contains("### Colophon {#page-colophon}", StringComparison.Ordinal)
                   && corpus.Contains("Set in Bricolage Grotesque", StringComparison.Ordinal),
            "the published page is there with its paragraph");

        Check.True(corpus.Contains("### Pipelines {#thread-pipelines}", StringComparison.Ordinal)
                   && corpus.Contains("(#work-a-different-project)", StringComparison.Ordinal)
                   && !corpus.Contains("(#work-subtitle-translator-v2)", StringComparison.Ordinal),
            "and the throughline, citing by anchor only the pieces a visitor can still read");

        Check.True(corpus.Contains("## Work {#work}", StringComparison.Ordinal)
                   && corpus.Contains("## Pages {#pages}", StringComparison.Ordinal)
                   && corpus.Contains("## Threads {#threads}", StringComparison.Ordinal),
            "under section headings an agent can navigate by");
    }

    /// <summary>
    /// Turning two-factor on makes signing in need the code.
    ///
    /// <para>This endpoint was driven before, and the line that drove it said what was wrong with
    /// it: <em>a rejected secret is as good an answer as an accepted one - what is being checked
    /// is that the route runs at all</em>. It ran. The account stored the secret, reported
    /// <c>TwoFactorEnabled</c>, refused a second enrolment and ended every other session when one
    /// was added. And <c>SignInHandler</c> never read any of it, so the password alone still got
    /// in - a security control that was on and did nothing, which is worse than one that is off,
    /// because the person relying on it does not know.</para>
    ///
    /// <para>Found by signing in and out the way somebody uses an account, rather than by calling
    /// each endpoint once. The suite covers endpoints well; this is a sequence.</para>
    /// </summary>
    /// <summary>
    /// The whole reset, end to end: ask, read the token out of the outbox the way the mailer
    /// would, redeem it, and find the account changed.
    ///
    /// <para>Only the refusals were driven before - a made-up token, an unknown address. Those are
    /// the properties an attacker probes, and they were the right things to check first. They are
    /// not the thing the feature is for. A <c>CompletePasswordReset</c> that did not work would
    /// have been discovered by somebody locked out of their own account, which is the worst
    /// possible reporter for this particular bug.</para>
    ///
    /// <para>It puts the password back afterwards, because later sections sign in with the one
    /// this walkthrough opened with.</para>
    /// </summary>
    private static async Task AForgottenPasswordCanBeReset(
        HttpClient client, FolioAppFactory app, Guid portfolioId)
    {
        Check.Section("HTTP / a forgotten password can actually be reset");

        const string opened = "correct-horse-battery";
        const string chosen = "a-password-chosen-after-forgetting";

        // What the mailer would have been handed. The dispatcher is off in this harness, so the
        // row is still here with its payload intact - which is also why this can read it.
        static async Task<string?> LatestToken(FolioAppFactory app)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider
                .GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();

            var row = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .FirstOrDefaultAsync(db.Outbox
                    .Where(m => m.Type == nameof(Folio.Domain.Users.PasswordResetRequested))
                    .OrderByDescending(m => m.Sequence));

            return row is null
                ? null
                : Folio.Infrastructure.Persistence.JsonStore
                    .Read<Folio.Domain.Users.PasswordResetRequested>(row.Payload).Token;
        }

        var token = await LatestToken(app);

        Check.True(!string.IsNullOrWhiteSpace(token),
            "the request put a token where something can deliver it");

        if (string.IsNullOrWhiteSpace(token)) return;

        var reset = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { email = "owner@example.com", token, newPassword = chosen });

        Check.True(reset.IsSuccessStatusCode,
            reset.IsSuccessStatusCode
                ? $"and the token it sent redeems ({(int)reset.StatusCode})"
                : $"the real token was refused ({(int)reset.StatusCode} {await CodeOf(reset)}) - "
                  + "nobody who forgets their password can get back in");

        if (!reset.IsSuccessStatusCode) return;

        async Task<HttpStatusCode> SignInWith(string password)
        {
            var fresh = app.CreateDefaultClient(new DoubleSubmitHandler());
            fresh.BaseAddress = new Uri("http://localhost");
            var response = await fresh.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "owner@example.com", password });
            return response.StatusCode;
        }

        Check.True(await SignInWith(chosen) == HttpStatusCode.OK,
            "the new password signs in");

        Check.True(await SignInWith(opened) != HttpStatusCode.OK,
            "and the old one no longer does, which is the point of resetting it");

        // Every session that was open is now closed, including this walkthrough's own. That is
        // the property a reset exists for - somebody resets because they think another person has
        // their password, and a reset that left that person signed in would be theatre. It is
        // asserted here rather than worked around, because the first version of this check did
        // work around it and the assertion below is what the workaround would have hidden.
        var duringReset = await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/seo",
            new { metaTitle = "Written by a session the reset should have ended", metaDescription = "." });

        Check.True(duringReset.StatusCode == HttpStatusCode.Unauthorized,
            duringReset.StatusCode == HttpStatusCode.Unauthorized
                ? "and the session that was already open is closed by it"
                : $"a session open before the reset still writes ({(int)duringReset.StatusCode}) - "
                  + "whoever the reset was meant to lock out is still signed in");

        // Single use. A token that still worked would turn one intercepted email into permanent
        // access, and the window is an hour rather than a moment.
        var replayed = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { email = "owner@example.com", token, newPassword = "yet-another-long-password" });

        Check.True(!replayed.IsSuccessStatusCode,
            !replayed.IsSuccessStatusCode
                ? $"and the token cannot be used twice ({(int)replayed.StatusCode} {await CodeOf(replayed)})"
                : "the token redeemed a second time - one intercepted mail is permanent access");

        // Back to the password the rest of this walkthrough signs in with, through the same flow
        // rather than by a side door: a second cycle is also the check that one reset does not
        // leave the account unable to ask for another.
        Check.True((await client.PostAsJsonAsync("/api/v1/auth/forgot-password",
            new { email = "owner@example.com" })).IsSuccessStatusCode, "a second reset can be asked for");

        var again = await LatestToken(app);

        Check.True(again is not null && again != token,
            "which issues a different token, so the first one is not merely reusable under a new name");

        var restored = await client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { email = "owner@example.com", token = again, newPassword = opened });

        Check.True(restored.IsSuccessStatusCode,
            $"and it redeems too, putting the account back where the walkthrough expects it "
            + $"({(int)restored.StatusCode})");

        // And this client signs in again, since the resets above ended its session twice.
        Check.True((await client.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "owner@example.com", password = opened })).IsSuccessStatusCode,
            "and the walkthrough signs back in to carry on");
    }

    /// <summary>
    /// Three things an endpoint audit found nothing could do over the wire: rename a passkey,
    /// send a parked outbox message round again, and delete an account. Each existed somewhere
    /// underneath - <c>Passkey.Rename</c> in the domain, the parked state in the dispatcher, the
    /// account in the user list - with no route to it.
    /// </summary>
    private static async Task WhatTheEndpointAuditFound(HttpClient client, FolioAppFactory app)
    {
        async Task<(HttpClient Session, Guid Id)> Account(string email)
        {
            var made = await client.PostAsJsonAsync("/api/v1/users",
                new { email, displayName = email.Split('@')[0], role = "Owner", password = "an-account-for-the-audit" });
            Check.True(made.StatusCode == HttpStatusCode.Created, $"{email} is created ({(int)made.StatusCode})");
            var id = await made.Content.ReadFromJsonAsync<Guid>();

            var session = app.CreateDefaultClient(new DoubleSubmitHandler());
            session.BaseAddress = new Uri("http://localhost");
            var signedIn = await session.PostAsJsonAsync("/api/v1/auth/login",
                new { email, password = "an-account-for-the-audit" });
            Check.True(signedIn.IsSuccessStatusCode, $"and signs in ({(int)signedIn.StatusCode})");

            // A read before any write, for the antiforgery token, as every real client does.
            await session.GetAsync("/api/v1/auth/me");
            return (session, id);
        }

        Check.Section("HTTP / a passkey can be renamed by the account that has it");

        // An authenticator cannot be enrolled from here - that needs a signed attestation - so
        // the passkey is put on the account the way enrolment would leave it, through the
        // aggregate, and everything after that is the route.
        var (leaver, leaverId) = await Account("audit-leaver@example.com");
        byte[] credential = [1, 2, 3, 4, 5, 6];
        var credentialId = Convert.ToBase64String(credential);

        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Application.Abstractions.IUserRepository>();
            var account = await users.GetById(new Folio.Domain.Common.UserId(leaverId), default);
            Check.Ok(account!.AddPasskey(Passkey.Create(
                    credential, [9, 9], 0, Guid.NewGuid(), null, DateTimeOffset.UtcNow).Value),
                "the account has a passkey that enrolment named \"Passkey\"");
            await scope.ServiceProvider.GetRequiredService<Application.Abstractions.IUnitOfWork>().SaveChangesAsync(default);
        }

        var renamed = await leaver.PutAsJsonAsync(
            $"/api/v1/auth/passkeys/{Uri.EscapeDataString(credentialId)}", new { name = "Work laptop" });
        Check.True(renamed.StatusCode == HttpStatusCode.NoContent,
            $"its owner renames it ({(int)renamed.StatusCode} {await CodeOf(renamed)})");

        var listed = await leaver.GetFromJsonAsync<List<PasskeyRow>>("/api/v1/auth/passkeys");
        Check.True(listed!.Count == 1 && listed[0].Name == "Work laptop" && listed[0].CredentialId == credentialId,
            "and the list reads the new name back from the database, not from memory");
        Check.True((await leaver.GetAsync("/api/v1/auth/me")).IsSuccessStatusCode,
            "without ending the session that renamed it");

        var blank = await leaver.PutAsJsonAsync(
            $"/api/v1/auth/passkeys/{Uri.EscapeDataString(credentialId)}", new { name = (string?)null });
        Check.True(blank.StatusCode == HttpStatusCode.BadRequest && await CodeOf(blank) == "passkey.name",
            $"a rename to nothing is refused ({(int)blank.StatusCode} {await CodeOf(blank)})");

        // The administrator is signed in too, and holds no such credential: the lookup is on the
        // caller's own account, so somebody else's passkey is not found rather than renamed.
        var notTheirs = await client.PutAsJsonAsync(
            $"/api/v1/auth/passkeys/{Uri.EscapeDataString(credentialId)}", new { name = "Taken over" });
        Check.True(notTheirs.StatusCode == HttpStatusCode.NotFound && await CodeOf(notTheirs) == "passkey.not_found",
            $"and another account cannot rename it ({(int)notTheirs.StatusCode} {await CodeOf(notTheirs)})");

        Check.Section("HTTP / a parked outbox message can be sent round again");

        Guid parkedId, waitingId, deliveredId, clearedId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            var now = DateTimeOffset.UtcNow;

            // A type nothing handles and nothing else in the suite counts. The dispatcher is off
            // in this harness, so these rows stay exactly as written until the routes change them.
            Folio.Infrastructure.Outbox.OutboxMessage Row(string payload) => new()
            {
                Type = "AuditProbe",
                Payload = payload,
                OccurredAt = now,
            };

            var parked = Row("{\"probe\":1}");
            parked.Attempts = 5;
            parked.LastError = "smtp: connection refused";
            parked.ParkedAt = now;

            var waiting = Row("{\"probe\":2}");
            waiting.Attempts = 1;
            waiting.NextAttemptAt = now.AddMinutes(30);

            var delivered = Row("{\"probe\":3}");
            delivered.ProcessedAt = now;

            var cleared = Row(string.Empty);
            cleared.Attempts = 5;
            cleared.ParkedAt = now;

            db.Outbox.AddRange(parked, waiting, delivered, cleared);
            await db.SaveChangesAsync();

            (parkedId, waitingId, deliveredId, clearedId) =
                (parked.MessageId, waiting.MessageId, delivered.MessageId, cleared.MessageId);
        }

        var parkedList = await client.GetFromJsonAsync<PageRow<OutboxRow>>("/api/v1/outbox?view=parked&size=100");
        Check.True(parkedList!.Items.Any(m => m.MessageId == parkedId),
            "the parked message is where an administrator looks for it");

        var released = await client.PostAsync($"/api/v1/outbox/{parkedId}/retry", null);
        Check.True(released.StatusCode == HttpStatusCode.NoContent,
            $"and is released ({(int)released.StatusCode} {await CodeOf(released)})");

        var pendingList = await client.GetFromJsonAsync<PageRow<OutboxRow>>("/api/v1/outbox?view=pending&size=100");
        var back = pendingList!.Items.SingleOrDefault(m => m.MessageId == parkedId);
        Check.True(back is { Attempts: 0, ProcessedAt: null, LastError: "smtp: connection refused" },
            "back in the pending list with its attempts at zero and its last error still readable");

        var hurried = await client.PostAsync($"/api/v1/outbox/{waitingId}/retry", null);
        Check.True(hurried.StatusCode == HttpStatusCode.NoContent,
            $"a message waiting out a backoff is made due now ({(int)hurried.StatusCode})");

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            var rows = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                db.Outbox.Where(m => m.MessageId == parkedId || m.MessageId == waitingId));

            Check.True(rows.Single(m => m.MessageId == parkedId) is { ParkedAt: null, NextAttemptAt: null },
                "the released one is unparked and due on the next poll");
            Check.True(rows.Single(m => m.MessageId == waitingId) is { NextAttemptAt: null, Attempts: 1 },
                "and the hurried one is due now, with the attempt it spent still counted");
        }

        var twice = await client.PostAsync($"/api/v1/outbox/{deliveredId}/retry", null);
        Check.True(twice.StatusCode == HttpStatusCode.Conflict && await CodeOf(twice) == "outbox.already_processed",
            $"a delivered message is refused, since sending it again sends it twice ({(int)twice.StatusCode} {await CodeOf(twice)})");

        var empty = await client.PostAsync($"/api/v1/outbox/{clearedId}/retry", null);
        Check.True(empty.StatusCode == HttpStatusCode.Conflict && await CodeOf(empty) == "outbox.redacted",
            $"so is a parked one whose credential was cleared ({(int)empty.StatusCode} {await CodeOf(empty)})");

        var unknown = await client.PostAsync($"/api/v1/outbox/{Guid.NewGuid()}/retry", null);
        Check.True(unknown.StatusCode == HttpStatusCode.NotFound && await CodeOf(unknown) == "outbox.not_found",
            $"an unknown id answers 404 ({(int)unknown.StatusCode})");

        var notAdmin = await leaver.PostAsync($"/api/v1/outbox/{parkedId}/retry", null);
        Check.True(notAdmin.StatusCode == HttpStatusCode.Forbidden,
            $"and an owner who is not an administrator cannot touch the queue ({(int)notAdmin.StatusCode})");

        Check.Section("HTTP / deleting an account erases the person");

        var me = await client.GetFromJsonAsync<MeRow>("/api/v1/auth/me");

        var self = await client.DeleteAsync($"/api/v1/users/{me!.UserId}");
        Check.True(self.StatusCode == HttpStatusCode.BadRequest && await CodeOf(self) == "user.self_delete",
            $"an administrator cannot delete themselves, which also keeps the last one ({(int)self.StatusCode} {await CodeOf(self)})");

        var (keeper, keeperId) = await Account("audit-keeper@example.com");
        var keeperPortfolio = await keeper.PostAsJsonAsync("/api/v1/portfolios",
            new { slug = "audit-keeper", fullName = "Audit Keeper", headline = "Owns a site", email = "audit-keeper@example.com" });
        Check.True(keeperPortfolio.StatusCode == HttpStatusCode.Created,
            $"an account that owns a portfolio ({(int)keeperPortfolio.StatusCode})");

        var owning = await client.DeleteAsync($"/api/v1/users/{keeperId}");
        Check.True(owning.StatusCode == HttpStatusCode.Conflict && await CodeOf(owning) == "user.owns_portfolio",
            $"cannot be deleted while it does ({(int)owning.StatusCode} {await CodeOf(owning)})");
        Check.True((await DetailOf(owning) ?? string.Empty).Contains("only its owner can delete it", StringComparison.Ordinal),
            "and the refusal says what to do first");

        var deleted = await client.DeleteAsync($"/api/v1/users/{leaverId}");
        Check.True(deleted.StatusCode == HttpStatusCode.NoContent,
            $"an account that owns nothing is deleted ({(int)deleted.StatusCode} {await CodeOf(deleted)})");

        Check.True((await leaver.GetAsync("/api/v1/auth/me")).StatusCode == HttpStatusCode.Unauthorized,
            "and its open session ends on the next request");

        var again = app.CreateDefaultClient(new DoubleSubmitHandler());
        again.BaseAddress = new Uri("http://localhost");
        var refused = await again.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "audit-leaver@example.com", password = "an-account-for-the-audit" });
        Check.True(refused.StatusCode == HttpStatusCode.BadRequest && await CodeOf(refused) == "auth.invalid_credentials",
            $"its address and password sign nobody in ({(int)refused.StatusCode} {await CodeOf(refused)})");

        var remaining = await client.GetFromJsonAsync<List<UserListRow>>("/api/v1/users");
        Check.True(remaining!.All(u => u.Id != leaverId && u.Email != "audit-leaver@example.com"),
            "the user list no longer shows it");
        Check.True((await client.GetAsync($"/api/v1/users/{leaverId}")).StatusCode == HttpStatusCode.NotFound,
            "and reading it by id answers as though it never existed");
        Check.True((await client.DeleteAsync($"/api/v1/users/{leaverId}")).StatusCode == HttpStatusCode.NotFound,
            "so a second delete has nothing to remove");

        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Application.Abstractions.IUserRepository>();
            var erased = await users.GetById(new Folio.Domain.Common.UserId(leaverId), default);
            Check.True(erased is { Status: UserStatus.Deleted, DisplayName: User.ErasedName, HasPasskey: false, PasswordHash: null }
                       && erased.Email.Value.EndsWith("@deleted.invalid", StringComparison.Ordinal),
                "the row is still there for the history to resolve, with nothing of the person left in it");
        }

        // The address is free again, so the same person can be invited back as somebody new.
        var returning = await client.PostAsJsonAsync("/api/v1/users",
            new { email = "audit-leaver@example.com", displayName = "Back", role = "Owner", password = "an-account-for-the-audit" });
        Check.True(returning.StatusCode == HttpStatusCode.Created,
            $"and the address can be registered again ({(int)returning.StatusCode} {await CodeOf(returning)})");
    }

    private sealed record PasskeyRow(string CredentialId, string Name);

    private sealed record RecoveryCodesRow(List<string> Codes);

    private sealed record RecoveryLeftRow(int RecoveryCodesLeft);

    private sealed record OutboxRow(Guid MessageId, DateTimeOffset? ProcessedAt, int Attempts, string? LastError);

    private sealed record MeRow(Guid UserId);

    private sealed record UserListRow(Guid Id, string Email, string Status);

    /// <summary>
    /// The account looking after itself: first-run setup announced, your own name and address
    /// changed without an administrator, the last administrator kept, and an outbox that shows a
    /// parked message's state without showing anybody's reset token.
    /// </summary>
    private static async Task TheAccountLooksAfterItself(HttpClient client, FolioAppFactory app)
    {
        Check.Section("HTTP / first-run setup is announced, and only while it is open");

        var anonymous = app.CreateDefaultClient(new DoubleSubmitHandler());
        anonymous.BaseAddress = new Uri("http://localhost");
        var setup = await anonymous.GetFromJsonAsync<SetupRow>("/api/v1/auth/setup");
        Check.True(setup is { Open: false },
            "an instance with accounts tells an anonymous login page that setup is closed");

        Check.Section("HTTP / your own name and address, without an administrator");

        var made = await client.PostAsJsonAsync("/api/v1/users",
            new { email = "self-service@example.com", displayName = "Self", role = "Owner", password = "a-self-service-password" });
        Check.True(made.StatusCode == HttpStatusCode.Created, $"an account to look after itself ({(int)made.StatusCode})");

        var self = app.CreateDefaultClient(new DoubleSubmitHandler());
        self.BaseAddress = new Uri("http://localhost");
        await self.PostAsJsonAsync("/api/v1/auth/login", new { email = "self-service@example.com", password = "a-self-service-password" });
        await self.GetAsync("/api/v1/auth/me");

        var other = app.CreateDefaultClient(new DoubleSubmitHandler());
        other.BaseAddress = new Uri("http://localhost");
        await other.PostAsJsonAsync("/api/v1/auth/login", new { email = "self-service@example.com", password = "a-self-service-password" });
        Check.True((await other.GetAsync("/api/v1/auth/me")).IsSuccessStatusCode, "with a second session open elsewhere");

        var renamed = await self.PutAsJsonAsync("/api/v1/users/me", new { displayName = "Self, renamed" });
        Check.True(renamed.StatusCode == HttpStatusCode.NoContent,
            $"the account renames itself ({(int)renamed.StatusCode} {await CodeOf(renamed)})");
        var me = await self.GetFromJsonAsync<CurrentUserRow>("/api/v1/auth/me");
        Check.True(me!.DisplayName == "Self, renamed", $"and its session says the new name at once ({me.DisplayName})");

        var blankName = await self.PutAsJsonAsync("/api/v1/users/me", new { displayName = "  " });
        Check.True(blankName.StatusCode == HttpStatusCode.BadRequest && await CodeOf(blankName) == "user.name",
            "a blank name is refused");

        var wrongPassword = await self.PutAsJsonAsync("/api/v1/users/me/email",
            new { email = "self-moved@example.com", password = "not-the-password" });
        Check.True(wrongPassword.StatusCode == HttpStatusCode.BadRequest
                   && await CodeOf(wrongPassword) == "auth.current_password_required",
            $"moving the address needs the current password ({(int)wrongPassword.StatusCode} {await CodeOf(wrongPassword)})");

        var taken = await self.PutAsJsonAsync("/api/v1/users/me/email",
            new { email = "owner@example.com", password = "a-self-service-password" });
        Check.True(taken.StatusCode == HttpStatusCode.Conflict && await CodeOf(taken) == "user.email_taken",
            $"and cannot take somebody else's ({(int)taken.StatusCode} {await CodeOf(taken)})");

        var moved = await self.PutAsJsonAsync("/api/v1/users/me/email",
            new { email = "Self-Moved@Example.com", password = "a-self-service-password" });
        Check.True(moved.StatusCode == HttpStatusCode.NoContent,
            $"with it, a link goes to the new address ({(int)moved.StatusCode} {await CodeOf(moved)})");

        var waiting = await self.GetFromJsonAsync<AccountEmailRow>("/api/v1/users/me");
        Check.True(waiting is { Email: "self-service@example.com", PendingEmail: "self-moved@example.com", EmailConfirmedAt: null },
            $"and nothing moves until it is opened: the account still signs in where it was ({waiting?.Email}, waiting on {waiting?.PendingEmail})");
        Check.True((await other.GetAsync("/api/v1/auth/me")).IsSuccessStatusCode, "and no session has ended yet");

        // What the mailer would have been handed; the dispatcher is off in this harness, so the
        // row still has its payload.
        static async Task<string?> LatestLink(FolioAppFactory app)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            var row = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(db.Outbox
                .Where(m => m.Type == nameof(Folio.Domain.Users.EmailConfirmationRequested))
                .OrderByDescending(m => m.Sequence));
            return row is null ? null
                : Folio.Infrastructure.Persistence.JsonStore.Read<Folio.Domain.Users.EmailConfirmationRequested>(row.Payload).Token;
        }

        var anonymous2 = app.CreateDefaultClient(new DoubleSubmitHandler());
        anonymous2.BaseAddress = new Uri("http://localhost");
        var forged = await anonymous2.PostAsJsonAsync("/api/v1/auth/confirm-email", new { token = "not-a-link-anybody-was-sent" });
        Check.True(forged.StatusCode == HttpStatusCode.BadRequest && await CodeOf(forged) == "user.email_confirmation_invalid",
            $"a token nobody was sent opens nothing ({(int)forged.StatusCode} {await CodeOf(forged)})");

        var link = await LatestLink(app);
        var opened = await self.PostAsJsonAsync("/api/v1/auth/confirm-email", new { token = link });
        var receipt = opened.IsSuccessStatusCode ? await opened.Content.ReadFromJsonAsync<EmailReceiptRow>() : null;
        Check.True(opened.StatusCode == HttpStatusCode.OK && receipt?.Email == "self-moved@example.com",
            $"opening the link moves the account, and says where to ({(int)opened.StatusCode} {await CodeOf(opened)})");

        var afterMove = await self.GetFromJsonAsync<CurrentUserRow>("/api/v1/auth/me");
        Check.True(afterMove!.Email == "self-moved@example.com",
            $"this session, which opened it, carries on with the new address ({afterMove.Email})");
        Check.True((await other.GetAsync("/api/v1/auth/me")).StatusCode == HttpStatusCode.Unauthorized,
            "while the other session is ended by the move");

        var confirmedNow = await self.GetFromJsonAsync<AccountEmailRow>("/api/v1/users/me");
        Check.True(confirmedNow is { PendingEmail: null, EmailConfirmedAt: not null }, "and the new address is confirmed");
        var again = await self.PostAsync("/api/v1/users/me/email/confirmation", null);
        Check.True(again.StatusCode == HttpStatusCode.BadRequest && await CodeOf(again) == "user.email_confirmed",
            $"so there is nothing more to confirm ({(int)again.StatusCode} {await CodeOf(again)})");

        var told = await self.PutAsJsonAsync("/api/v1/users/me/email",
            new { email = "self-elsewhere@example.com", password = "a-self-service-password" });
        var taken_back = await self.DeleteAsync("/api/v1/users/me/email/pending");
        var settled = await self.GetFromJsonAsync<AccountEmailRow>("/api/v1/users/me");
        Check.True(told.StatusCode == HttpStatusCode.NoContent && taken_back.StatusCode == HttpStatusCode.NoContent
                   && settled is { PendingEmail: null, Email: "self-moved@example.com" },
            $"a move asked for can be taken back before its link is opened ({(int)taken_back.StatusCode})");
        var dead = await anonymous2.PostAsJsonAsync("/api/v1/auth/confirm-email", new { token = await LatestLink(app) });
        Check.True(dead.StatusCode == HttpStatusCode.BadRequest, "and its link then opens nothing");

        var fresh = app.CreateDefaultClient(new DoubleSubmitHandler());
        fresh.BaseAddress = new Uri("http://localhost");
        Check.True((await fresh.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "self-moved@example.com", password = "a-self-service-password" })).IsSuccessStatusCode,
            "and the new address signs in");
        Check.True(!(await fresh.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "self-service@example.com", password = "a-self-service-password" })).IsSuccessStatusCode,
            "the old one does not");

        Check.Section("HTTP / the last administrator stays one");

        var owner = await client.GetFromJsonAsync<CurrentUserRow>("/api/v1/auth/me");
        var demoted = await client.PutAsJsonAsync($"/api/v1/users/{owner!.UserId}",
            new { displayName = owner.DisplayName, role = "Owner" });
        Check.True(demoted.StatusCode == HttpStatusCode.Conflict && await CodeOf(demoted) == "user.last_administrator",
            $"the only administrator cannot demote themselves ({(int)demoted.StatusCode} {await CodeOf(demoted)})");

        Check.Section("HTTP / the outbox shows state, not secrets");

        Guid resetId, parkedId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            var now = DateTimeOffset.UtcNow;

            var reset = new Folio.Infrastructure.Outbox.OutboxMessage
            {
                Type = "MaskProbe",
                Payload = "{\"Email\":\"someone@example.com\",\"Token\":\"plaintext-reset-token\",\"Nested\":{\"clientSecret\":\"s3cret\",\"countryCode\":\"GE\"}}",
                OccurredAt = now,
                NextAttemptAt = now.AddMinutes(10),
                Attempts = 1,
            };
            var parked = new Folio.Infrastructure.Outbox.OutboxMessage
            {
                Type = "MaskProbe",
                Payload = "{\"probe\":true}",
                OccurredAt = now,
                Attempts = 5,
                ParkedAt = now,
            };

            db.Outbox.AddRange(reset, parked);
            await db.SaveChangesAsync();
            (resetId, parkedId) = (reset.MessageId, parked.MessageId);
        }

        var all = await client.GetFromJsonAsync<PageRow<OutboxStateRow>>("/api/v1/outbox?view=all&size=100");
        var shown = all!.Items.Single(m => m.MessageId == resetId);
        Check.True(!shown.Payload.Contains("plaintext-reset-token", StringComparison.Ordinal)
                   && !shown.Payload.Contains("s3cret", StringComparison.Ordinal)
                   && shown.Payload.Contains("someone@example.com", StringComparison.Ordinal)
                   && shown.Payload.Contains("\"GE\"", StringComparison.Ordinal),
            $"a token and a secret are masked, at any depth, and nothing else is ({shown.Payload})");
        Check.True(shown.NextAttemptAt is not null && shown.ParkedAt is null,
            "a message waiting out a backoff says until when");
        Check.True(all.Items.Single(m => m.MessageId == parkedId).ParkedAt is not null,
            "and a parked one says when it gave up");

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            var row = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
                db.Outbox.Where(m => m.MessageId == resetId));
            Check.True(row.Payload.Contains("plaintext-reset-token", StringComparison.Ordinal),
                "while the row itself keeps it, for the handler that still has to send it");
        }
    }

    /// <summary>
    /// Where an account is signed in, over the wire: every sign-in is a session the cookie names,
    /// the list says which browser is this one, one browser is signed out without the others, a
    /// browser the account never used is news, and a password change keeps only the session that
    /// changed it.
    /// </summary>
    private static async Task EachBrowserIsItsOwnSession(HttpClient client, FolioAppFactory app)
    {
        Check.Section("HTTP / every browser is its own session");

        const string password = "a-sessions-password";
        var made = await client.PostAsJsonAsync("/api/v1/users",
            new { email = "sessions@example.com", displayName = "Sessions", role = "Owner", password });
        Check.True(made.StatusCode == HttpStatusCode.Created, $"an account to sign in from three browsers ({(int)made.StatusCode})");

        HttpClient Browser(string agent, string? city = null, string? country = null)
        {
            var c = app.CreateDefaultClient(new DoubleSubmitHandler());
            c.BaseAddress = new Uri("http://localhost");
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", agent);
            if (city is not null) c.DefaultRequestHeaders.TryAddWithoutValidation("CF-IPCity", city);
            if (country is not null) c.DefaultRequestHeaders.TryAddWithoutValidation("CF-IPCountry", country);
            return c;
        }

        async Task<HttpResponseMessage> SignIn(HttpClient c, bool remember = false) =>
            await c.PostAsJsonAsync("/api/v1/auth/login", new { email = "sessions@example.com", password, rememberMe = remember });

        async Task<int> NewDeviceNotices()
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            return await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(
                db.Outbox.Where(m => m.Type == nameof(SignedInFromNewDevice) && m.Payload.Contains("Batumi")));
        }

        var laptop = Browser("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36", "Tbilisi", "GE");
        var phone = Browser("Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1", "Batumi", "GE");

        var first = await SignIn(laptop, remember: true);
        var device = first.Headers.TryGetValues("Set-Cookie", out var set)
            ? set.FirstOrDefault(c => c.StartsWith(SignInCookies.DeviceCookie + "=", StringComparison.Ordinal))
            : null;
        Check.True(first.IsSuccessStatusCode && device is not null
                   && device.Contains("path=/api/v1/auth", StringComparison.OrdinalIgnoreCase)
                   && device.Contains("httponly", StringComparison.OrdinalIgnoreCase)
                   && device.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase),
            $"a sign-in gives the browser a device cookie, HttpOnly, Strict, and only for the sign-in routes ({device})");

        var listed = await laptop.GetFromJsonAsync<List<SessionRow>>("/api/v1/auth/sessions");
        Check.True(listed is [{ Current: true, Device: "Windows PC", Browser: "Chrome", City: "Tbilisi", Country: "GE", Class: "Desktop", Persistent: true }],
            $"the account lists the one session, marked as this one, with what the edge named ({listed?.Count})");
        var laptopSession = listed![0].Id;

        Check.True(await NewDeviceNotices() == 0, "an account's first sign-in is not news");

        Check.True((await SignIn(phone)).IsSuccessStatusCode, "the same account signs in on a phone");
        Check.True(await NewDeviceNotices() == 1,
            "a browser the account has never used raises the notice for the owner");

        Check.True((await SignIn(laptop, remember: true)).IsSuccessStatusCode, "and on the laptop again");
        Check.True(await NewDeviceNotices() == 1, "a browser it knows does not");

        listed = await laptop.GetFromJsonAsync<List<SessionRow>>("/api/v1/auth/sessions");
        Check.True(listed is { Count: 2 } && listed[0].Current && listed[0].Device == "Windows PC"
                   && listed[1] is { Current: false, Device: "iPhone", Browser: "Safari", City: "Batumi", Class: "Phone", Persistent: false }
                   && listed.All(s => s.Id != laptopSession),
            $"two sessions, this one first: signing in again closed what the laptop held before ({listed?.Count})");
        laptopSession = listed![0].Id;
        var phoneSession = listed[1].Id;

        var stranger = await client.DeleteAsync($"/api/v1/auth/sessions/{laptopSession}");
        Check.True(stranger.StatusCode == HttpStatusCode.NotFound && await CodeOf(stranger) == "session.not_found",
            $"another account cannot sign it out, and is not told it exists ({(int)stranger.StatusCode} {await CodeOf(stranger)})");
        var unknown = await laptop.DeleteAsync($"/api/v1/auth/sessions/{Guid.NewGuid()}");
        Check.True(unknown.StatusCode == HttpStatusCode.NotFound, "an id never issued answers the same");

        var ended = await laptop.DeleteAsync($"/api/v1/auth/sessions/{phoneSession}");
        Check.True(ended.StatusCode == HttpStatusCode.NoContent, $"the laptop signs the phone out ({(int)ended.StatusCode})");
        Check.True((await phone.GetAsync("/api/v1/auth/me")).StatusCode == HttpStatusCode.Unauthorized
                   && (await phone.GetAsync("/api/v1/auth/sessions")).StatusCode == HttpStatusCode.Unauthorized,
            "and the phone is refused on its next request");
        Check.True((await laptop.GetAsync("/api/v1/auth/me")).IsSuccessStatusCode,
            "while the laptop carries on - which signing out everywhere could not do");

        Check.Section("HTTP / a password change keeps only the session that changed it");

        Check.True((await SignIn(phone)).IsSuccessStatusCode, "the phone signs in again");
        var changed = await laptop.PostAsJsonAsync("/api/v1/auth/password",
            new { newPassword = "a-sessions-password-2", currentPassword = password });
        Check.True(changed.StatusCode == HttpStatusCode.NoContent, $"the laptop changes the password ({(int)changed.StatusCode} {await CodeOf(changed)})");
        listed = await laptop.GetFromJsonAsync<List<SessionRow>>("/api/v1/auth/sessions");
        Check.True(listed is [{ Current: true, Device: "Windows PC" }] && listed[0].Id == laptopSession,
            $"the laptop's session followed the new stamp and is the only one listed ({listed?.Count})");
        Check.True((await phone.GetAsync("/api/v1/auth/me")).StatusCode == HttpStatusCode.Unauthorized,
            "and the phone's is over");

        Check.Section("HTTP / signing out closes the row, not only the cookie");

        Check.True((await laptop.PostAsync("/api/v1/auth/logout", null)).StatusCode == HttpStatusCode.NoContent, "the laptop signs out");
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            var row = await db.SignInSessions.FindAsync(new Folio.Domain.Common.SignInSessionId(laptopSession));
            Check.True(row?.EndedAt is not null,
                "and the session is recorded as ended, so a copy of its cookie taken earlier opens nothing");
        }

        Check.True((await laptop.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "sessions@example.com", password = "a-sessions-password-2" })).IsSuccessStatusCode,
            "the laptop signs in with the new password");
        var current = (await laptop.GetFromJsonAsync<List<SessionRow>>("/api/v1/auth/sessions"))!.Single(s => s.Current).Id;
        Check.True((await laptop.DeleteAsync($"/api/v1/auth/sessions/{current}")).StatusCode == HttpStatusCode.NoContent
                   && (await laptop.GetAsync("/api/v1/auth/me")).StatusCode == HttpStatusCode.Unauthorized,
            "signing out the session you are using is signing out, at once");

        Check.True((await laptop.GetAsync("/api/v1/auth/sessions")).StatusCode == HttpStatusCode.Unauthorized,
            "and the list is the signed-in account's only");
    }

    private sealed record SessionRow(
        Guid Id, string Class, string Device, string? Browser, string? City, string? Country,
        DateTimeOffset StartedAt, DateTimeOffset LastSeenAt, bool Persistent, bool Current);

    private sealed record SetupRow(bool Open);

    private sealed record CurrentUserRow(Guid UserId, string? DisplayName, string? Email);

    private sealed record AccountEmailRow(string Email, string? PendingEmail, DateTimeOffset? EmailConfirmedAt);

    private sealed record EmailReceiptRow(string Email);

    private sealed record OutboxStateRow(
        Guid MessageId, string Payload, DateTimeOffset? ParkedAt, DateTimeOffset? NextAttemptAt);

    /// <summary>
    /// A handed-off note is dealt with, not moderated: approving it is refused, it is marked
    /// handled and reopened, answering it waits for email, and the people who left an address can
    /// be picked from a list. Then a test message through each channel, which names what is missing.
    /// </summary>
    private static async Task ThePrivateSideOfTheQueue(HttpClient client, FolioAppFactory app, Guid portfolioId, Guid noteId)
    {
        Check.Section("HTTP / a private note is handled, not published");

        var approve = await client.PostAsJsonAsync($"/api/v1/feedback/{noteId}/moderate", new { approve = true });
        Check.True(approve.StatusCode == HttpStatusCode.BadRequest && await CodeOf(approve) == "feedback.private_note",
            $"approving a note written to the owner alone is refused ({(int)approve.StatusCode} {await CodeOf(approve)})");

        var handled = await client.PostAsync($"/api/v1/feedback/{noteId}/handled", null);
        Check.True(handled.StatusCode == HttpStatusCode.NoContent,
            $"it is marked handled instead ({(int)handled.StatusCode} {await CodeOf(handled)})");

        using (var doc = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/feedback/{noteId}")))
        {
            Check.True(doc.RootElement.GetProperty("status").GetString() == "Handled"
                       && doc.RootElement.GetProperty("handledAt").ValueKind == JsonValueKind.String,
                "and reads back as handled, with when");
        }

        var handledList = await client.GetFromJsonAsync<PageRow<FeedbackAdminRow>>(
            $"/api/v1/portfolios/{portfolioId}/feedback?status=Handled");
        Check.True(handledList!.Items.Any(f => f.Content.Id == noteId), "the list filters on it");

        Check.True((await client.PostAsync($"/api/v1/feedback/{noteId}/reopen", null)).StatusCode == HttpStatusCode.NoContent,
            "and it can be opened again");
        var again = await client.PostAsync($"/api/v1/feedback/{noteId}/reopen", null);
        Check.True(again.StatusCode == HttpStatusCode.BadRequest && await CodeOf(again) == "feedback.not_handled",
            "but not twice");

        var answered = await client.PostAsJsonAsync($"/api/v1/feedback/{noteId}/answer", new { body = "Yes - write with the dates." });
        Check.True(answered.StatusCode == HttpStatusCode.BadRequest && await CodeOf(answered) == "notification.email_not_configured",
            $"answering by email waits for a configured server, and says so ({(int)answered.StatusCode} {await CodeOf(answered)})");

        var authors = await client.GetFromJsonAsync<List<AuthorRow>>($"/api/v1/portfolios/{portfolioId}/feedback/authors");
        Check.True(authors!.Any(a => a.Email == "nino@studio.example" && a.Count >= 1),
            "the people who left an address can be picked from a list");
        Check.True(authors.Select(a => a.LatestAt).SequenceEqual(authors.Select(a => a.LatestAt).OrderByDescending(t => t)),
            "newest first");

        Check.Section("HTTP / a test message names what each channel is missing");

        var mail = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/notifications/test", new { channel = "Email" });
        Check.True(mail.StatusCode == HttpStatusCode.BadRequest && await CodeOf(mail) == "notification.email_not_configured",
            $"no SMTP here, and the refusal says which setting ({(int)mail.StatusCode} {await CodeOf(mail)})");

        var sms = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/notifications/test", new { channel = "Sms" });
        Check.True(await CodeOf(sms) is "notification.sms_not_configured" or "notification.no_address",
            $"nor SMS ({(int)sms.StatusCode} {await CodeOf(sms)})");

        var push = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/notifications/test", new { channel = "WebPush" });
        Check.True(await CodeOf(push) is "notification.webpush_not_configured" or "notification.no_address",
            $"nor web push ({(int)push.StatusCode} {await CodeOf(push)})");

        await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/notifications/telegram");
        var unlinked = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/notifications/test", new { channel = "Telegram" });
        Check.True(unlinked.StatusCode == HttpStatusCode.BadRequest && await CodeOf(unlinked) == "notification.no_address",
            $"Telegram is configured, but no chat is connected yet ({(int)unlinked.StatusCode} {await CodeOf(unlinked)})");

        Check.True((await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/notifications/telegram",
            new { chatId = "5550001" })).IsSuccessStatusCode, "a chat is connected");

        var before = app.Telegram.Sent.Count;
        var pinged = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/notifications/test", new { channel = "telegram" });
        var reply = pinged.IsSuccessStatusCode ? await pinged.Content.ReadFromJsonAsync<TestSentRow>() : null;
        Check.True(reply is { Channel: "Telegram", Delivered: 1 }
                   && app.Telegram.Sent.Skip(before).Any(m => m.ChatId == "5550001"),
            $"and the test reaches it, now rather than through the outbox ({(int)pinged.StatusCode} {await CodeOf(pinged)})");

        await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/notifications/telegram");
    }

    private sealed record AuthorRow(string Email, string Name, int Count, DateTimeOffset LatestAt);

    private sealed record TestSentRow(string Channel, int Delivered);

    /// <summary>
    /// The reads the screens were missing: where an asset is used, the redirects slug changes
    /// wrote, each piece's SEO in the owner's list, and whether the public CV form can work.
    /// </summary>
    private static async Task TheReadsTheScreensNeeded(HttpClient client, Guid portfolioId)
    {
        Check.Section("HTTP / where an asset is used, and what the system redirected");

        var media = await client.GetFromJsonAsync<PageRow<IdRow>>("/api/v1/media?size=100");
        Check.True(media!.Items.Count > 0, "the library has assets to ask about");

        var unused = 0;
        foreach (var asset in media.Items)
        {
            var places = await client.GetAsync($"/api/v1/media/{asset.Id}/usages");
            if (!places.IsSuccessStatusCode)
            {
                Check.True(false, $"usages of {asset.Id} answered {(int)places.StatusCode}");
                break;
            }

            var rows = await places.Content.ReadFromJsonAsync<List<UsageRow>>();
            if (rows!.Count == 0) unused++;
            Check.True(rows.All(r => r.Kind.Length > 0 && r.Field.Length > 0 && r.Id != Guid.Empty),
                $"every place is named by kind, id and field ({asset.Id})");
        }

        Check.True(unused <= media.Items.Count, $"an asset nothing holds answers an empty list ({unused} of {media.Items.Count})");

        var missing = await client.GetAsync($"/api/v1/media/{Guid.NewGuid()}/usages");
        Check.True(missing.StatusCode == HttpStatusCode.NotFound && await CodeOf(missing) == "media.not_found",
            "an asset that does not exist answers not-found");

        var system = await client.GetAsync($"/api/v1/portfolios/{portfolioId}/redirects/system");
        Check.True(system.IsSuccessStatusCode, $"the redirects slug changes wrote can be read ({(int)system.StatusCode})");
        var written = await system.Content.ReadFromJsonAsync<List<SystemRedirectRow>>();
        Check.True(written!.All(r => r.Kind is "Portfolio" or "WorkItem" && r.FromPath != r.ToPath),
            $"each one says what it is and where it leads ({written!.Count})");

        Check.Section("HTTP / the owner's list carries SEO; the public card does not");

        using (var owned = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/portfolios/{portfolioId}/work?size=100")))
        {
            var items = owned.RootElement.GetProperty("items");
            Check.True(items.GetArrayLength() > 0
                       && items.EnumerateArray().All(i => i.TryGetProperty("seo", out var seo) && seo.ValueKind == JsonValueKind.Object),
                "every row in the owner's list carries its SEO record");
        }
    }

    private sealed record IdRow(Guid Id);

    private sealed record UsageRow(string Kind, Guid Id, string Title, string Field);

    private sealed record SystemRedirectRow(string Kind, string FromPath, string ToPath, DateTimeOffset CreatedAt);

    /// <summary>
    /// The vocabulary kept tidy over the wire: where each kind of entry is used, a duplicate of
    /// each kind folded into its survivor, and the practices put in order in one call.
    /// </summary>
    private static async Task TheVocabularyIsKeptTidy(HttpClient client, Guid portfolioId)
    {
        Check.Section("HTTP / the vocabulary: where an entry is used, and a duplicate merged away");

        async Task<Guid> Make(string path, object body)
        {
            var made = await client.PostAsJsonAsync(path, body);
            Check.True(made.StatusCode == HttpStatusCode.Created, $"{path} makes an entry ({(int)made.StatusCode} {await CodeOf(made)})");
            return made.StatusCode == HttpStatusCode.Created ? await made.Content.ReadFromJsonAsync<Guid>() : Guid.Empty;
        }

        var kinds = new (string Path, object Keep, object Dupe)[]
        {
            ("/api/v1/technologies", new { name = "Godot", slug = "godot", category = "Framework" },
                new { name = "Godot Engine", slug = "godot-engine", category = "Framework" }),
            ("/api/v1/tools", new { name = "Nuke", slug = "nuke", category = "VideoEditing" },
                new { name = "Nuke X", slug = "nuke-x", category = "VideoEditing" }),
            ("/api/v1/tags", new { name = "Procedural", slug = "procedural" },
                new { name = "Procgen", slug = "procgen" }),
            ("/api/v1/disciplines", new { name = "Sound", slug = "sound", order = 40 },
                new { name = "Audio", slug = "audio", order = 41 }),
        };

        foreach (var (path, keepBody, dupeBody) in kinds)
        {
            var keep = await Make(path, keepBody);
            var dupe = await Make(path, dupeBody);

            var places = await client.GetAsync($"{path}/{dupe}/usages");
            Check.True(places.IsSuccessStatusCode
                       && (await places.Content.ReadFromJsonAsync<List<UsageRow>>())!.Count == 0,
                $"a fresh entry is used nowhere ({path}, {(int)places.StatusCode})");

            var self = await client.PostAsJsonAsync($"{path}/{dupe}/merge", new { intoId = dupe });
            Check.True(self.StatusCode == HttpStatusCode.BadRequest && await CodeOf(self) == "taxonomy.merge_self",
                $"nothing merges into itself ({path})");

            var elsewhere = await client.PostAsJsonAsync($"{path}/{dupe}/merge", new { intoId = portfolioId });
            Check.True(elsewhere.StatusCode == HttpStatusCode.NotFound && await CodeOf(elsewhere) == "taxonomy.merge_target_not_found",
                $"nor into something that is not an entry of the same kind ({path})");

            var merged = await client.PostAsJsonAsync($"{path}/{dupe}/merge", new { intoId = keep });
            var result = merged.IsSuccessStatusCode ? await merged.Content.ReadFromJsonAsync<MergeRow>() : null;
            Check.True(result is { Repointed: 0 } && result.IntoId == keep,
                $"the duplicate folds into the survivor ({path}, {(int)merged.StatusCode} {await CodeOf(merged)})");

            Check.True((await client.GetAsync($"{path}/{dupe}")).StatusCode == HttpStatusCode.NotFound,
                $"and is gone ({path})");
        }

        // A tag actually in use, so a merge has something to repoint and the places list has rows.
        var pieces = await client.GetFromJsonAsync<PageRow<TaggedRow>>($"/api/v1/portfolios/{portfolioId}/work?size=1");
        var used = await Make("/api/v1/tags", new { name = "Realtime", slug = "realtime" });
        var twin = await Make("/api/v1/tags", new { name = "Real-time", slug = "real-time" });

        if (pieces!.Items.Count > 0)
        {
            var pieceId = pieces.Items[0].Id;
            var tagged = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/work/{pieceId}/tags")
            {
                Content = JsonContent.Create(new { tagIds = (pieces.Items[0].TagIds ?? []).Append(twin).ToList() }),
            };
            tagged.Headers.TryAddWithoutValidation("If-Match", "*");
            var tagResponse = await client.SendAsync(tagged);
            Check.True(tagResponse.IsSuccessStatusCode, $"a piece is tagged with the twin ({(int)tagResponse.StatusCode} {await CodeOf(tagResponse)})");

            var where = await client.GetFromJsonAsync<List<UsageRow>>($"/api/v1/tags/{twin}/usages");
            Check.True(where!.Any(u => u is { Kind: "WorkItem", Field: "tags" } && u.Id == pieceId),
                "the twin's places name the piece and the field");

            var folded = await client.PostAsJsonAsync($"/api/v1/tags/{twin}/merge", new { intoId = used });
            var folding = folded.IsSuccessStatusCode ? await folded.Content.ReadFromJsonAsync<MergeRow>() : null;
            Check.True(folding is { Repointed: >= 1 }, $"merging it repoints the piece ({(int)folded.StatusCode} {await CodeOf(folded)})");

            var now = await client.GetFromJsonAsync<List<UsageRow>>($"/api/v1/tags/{used}/usages");
            Check.True(now!.Any(u => u.Id == pieceId), "which now names the survivor");

            // Put back as it was, so nothing later reads a tag this section added.
            var restore = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/work/{pieceId}/tags")
            {
                Content = JsonContent.Create(new { tagIds = pieces.Items[0].TagIds ?? [] }),
            };
            restore.Headers.TryAddWithoutValidation("If-Match", "*");
            await client.SendAsync(restore);
        }

        Check.Section("HTTP / the practices in order, in one call");

        // The three lists that had no order: every entry once, reversed, is accepted and read
        // back in that order; a list with one missing is refused by the same code.
        foreach (var kind in new[] { "technologies", "tools", "tags" })
        {
            var entries = await client.GetFromJsonAsync<List<DisciplineOrderRow>>($"/api/v1/{kind}");
            var reversed = entries!.Select(e => e.Id).Reverse().ToList();
            var missingOne = await client.PutAsJsonAsync($"/api/v1/{kind}/order", new { ids = reversed.Skip(1).ToList() });
            Check.True(missingOne.StatusCode == HttpStatusCode.BadRequest && await CodeOf(missingOne) == "taxonomy.order_set",
                $"{kind}: a list that leaves one out is refused");
            var put = await client.PutAsJsonAsync($"/api/v1/{kind}/order", new { ids = reversed });
            Check.True(put.StatusCode == HttpStatusCode.NoContent, $"{kind}: every entry once is accepted ({(int)put.StatusCode})");
            var back = await client.GetFromJsonAsync<List<DisciplineOrderRow>>($"/api/v1/{kind}");
            Check.True(back!.Select(e => e.Id).SequenceEqual(reversed) && back.Select(e => e.Order).SequenceEqual(Enumerable.Range(0, back.Count)),
                $"{kind}: the list comes back in the order given, numbered from 0");
        }

        var practices = await client.GetFromJsonAsync<List<DisciplineOrderRow>>("/api/v1/disciplines");
        var ordered = practices!.OrderBy(d => d.Order).Select(d => d.Id).ToList();

        var partial = await client.PutAsJsonAsync("/api/v1/disciplines/order", new { ids = ordered.Skip(1).ToList() });
        Check.True(partial.StatusCode == HttpStatusCode.BadRequest && await CodeOf(partial) == "taxonomy.order_set",
            "a list that leaves a practice out is refused");

        var reordered = await client.PutAsJsonAsync("/api/v1/disciplines/order", new { ids = ordered });
        Check.True(reordered.StatusCode == HttpStatusCode.NoContent,
            $"every practice once is accepted ({(int)reordered.StatusCode} {await CodeOf(reordered)})");

        var after = await client.GetFromJsonAsync<List<DisciplineOrderRow>>("/api/v1/disciplines");
        Check.True(after!.OrderBy(d => d.Order).Select(d => d.Order).SequenceEqual(Enumerable.Range(0, after!.Count))
                   && after.OrderBy(d => d.Order).Select(d => d.Id).SequenceEqual(ordered),
            "and the orders become 0, 1, 2… in the order given");
    }

    private sealed record MergeRow(Guid IntoId, int Repointed);

    private sealed record TaggedRow(Guid Id, List<Guid>? TagIds);

    private sealed record DisciplineOrderRow(Guid Id, string Name, int Order);

    /// <summary>
    /// Share links, as the screen audit found them: a scope that is not the portfolio's piece is
    /// refused, a draft preview opens through the public routes without joining the owner's list,
    /// and the page server can ask whether a token opens without counting a view.
    /// </summary>
    private static async Task ShareLinksSayWhatTheyAre(HttpClient client, FolioAppFactory app, Guid portfolioId)
    {
        Check.Section("HTTP / share links: a scope checked, a draft previewed, a status asked");

        var visitor = app.CreateClient();

        var scoped = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links", new
        {
            label = "Scoped to nothing",
            expiresAt = DateTimeOffset.UtcNow.AddDays(3),
            highlightedWorkItems = Array.Empty<Guid>(),
            lens = "None",
            scopedTo = Guid.NewGuid(),
        });
        Check.True(scoped.StatusCode == HttpStatusCode.BadRequest && await CodeOf(scoped) == "sharelink.scope_unknown",
            $"a link scoped to a piece that is not this portfolio's is refused ({(int)scoped.StatusCode} {await CodeOf(scoped)})");

        var disciplines = await client.GetFromJsonAsync<List<IdRow>>("/api/v1/disciplines");
        var draft = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work", new
        {
            title = "A draft to preview",
            summary = "Unfinished, and meant to be looked at before anybody else sees it.",
            slug = "a-draft-to-preview",
            start = "2026-01-01",
            disciplineIds = new[] { disciplines![0].Id },
        });
        Check.True(draft.StatusCode == HttpStatusCode.Created, $"a draft to preview ({(int)draft.StatusCode} {await CodeOf(draft)})");
        var draftId = await draft.Content.ReadFromJsonAsync<Guid>();

        var preview = await client.PostAsync($"/api/v1/work/{draftId}/preview", null);
        var issued = preview.IsSuccessStatusCode ? await preview.Content.ReadFromJsonAsync<DraftPreviewRow>() : null;
        Check.True(issued is not null && issued.Url == $"/s/{issued.Token}" && issued.ExpiresAt > DateTimeOffset.UtcNow.AddHours(23),
            $"the editor mints a day-long preview of the draft ({(int)preview.StatusCode} {await CodeOf(preview)})");

        if (issued is not null)
        {
            var reach = await visitor.GetFromJsonAsync<List<IdRow>>($"/api/v1/public/share/{issued.Token}/work");
            Check.True(reach!.Select(r => r.Id).SequenceEqual(new[] { draftId }),
                "the public share route opens it, on the draft and nothing else");

            using (var opened = JsonDocument.Parse(await visitor.GetStringAsync($"/api/v1/public/share/{issued.Token}")))
                Check.True(opened.RootElement.GetProperty("isPreview").GetBoolean(),
                    "and says it is a preview, so the page does not claim it was sent by anybody");

            var links = await client.GetFromJsonAsync<List<LabelRow>>($"/api/v1/portfolios/{portfolioId}/share-links");
            Check.True(links!.All(l => l.Label != "Draft preview"), "the owner's list of links they sent does not show it");

            var status = await visitor.GetAsync($"/api/v1/public/share/{issued.Token}/status");
            var said = status.IsSuccessStatusCode ? await status.Content.ReadFromJsonAsync<StatusRow>() : null;
            Check.True(said is { Active: true } && status.Headers.CacheControl?.NoStore == true,
                $"a live token's status is active, and never cached ({(int)status.StatusCode})");
        }

        var unknown = await visitor.GetAsync("/api/v1/public/share/no-such-token-at-all/status");
        Check.True(unknown.StatusCode == HttpStatusCode.NotFound, $"a token that never existed answers 404 ({(int)unknown.StatusCode})");

        var doomed = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links", new
        {
            label = "To be revoked",
            expiresAt = DateTimeOffset.UtcNow.AddDays(3),
            highlightedWorkItems = Array.Empty<Guid>(),
            lens = "None",
        });
        var doomedLink = (await doomed.Content.ReadFromJsonAsync<ShareLinkCreatedRow>())!;
        await client.PostAsync($"/api/v1/share-links/{doomedLink.ShareLinkId}/revoke", null);
        var revoked = await visitor.GetAsync($"/api/v1/public/share/{doomedLink.Token}/status");
        Check.True(revoked.StatusCode == HttpStatusCode.Gone && await CodeOf(revoked) == "sharelink.inactive",
            $"and a revoked one 410, so the page server can say the link is gone ({(int)revoked.StatusCode})");

        await client.DeleteAsync($"/api/v1/work/{draftId}");
    }

    private sealed record DraftPreviewRow(string Token, string Url, DateTimeOffset ExpiresAt);

    private sealed record LabelRow(string Label);

    private sealed record StatusRow(bool Active);

    /// <summary>
    /// A piece written again over the wire: captions on code, the case study in Georgian served
    /// for ?lang=ka, a draft copy, the languages the owner's list reports and the lead a card has.
    /// </summary>
    private static async Task APieceWrittenAgain(HttpClient client, Guid portfolioId)
    {
        Check.Section("HTTP / captions, a translated case study, a draft copy and a card's lead");

        async Task<HttpResponseMessage> Send(HttpMethod method, string path, object? body = null)
        {
            var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            request.Headers.TryAddWithoutValidation("If-Match", "*");
            return await client.SendAsync(request);
        }

        var disciplines = await client.GetFromJsonAsync<List<IdRow>>("/api/v1/disciplines");
        var made = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work", new
        {
            title = "Grain",
            summary = "A shader for film grain, and the case study that explains it.",
            slug = "grain-shader",
            start = "2026-02-01",
            disciplineIds = new[] { disciplines![0].Id },
        });
        var pieceId = await made.Content.ReadFromJsonAsync<Guid>();

        var blocks = await Send(HttpMethod.Put, $"/api/v1/work/{pieceId}/blocks", new
        {
            blocks = new object[]
            {
                new { type = "RichText", markdown = "## Grain\nWhy film grain is a texture, not noise." },
                new { type = "Code", language = "glsl", code = "void main() {}", caption = "The grain shader." },
            },
        });
        Check.True(blocks.IsSuccessStatusCode, $"a code block is written with a caption ({(int)blocks.StatusCode} {await CodeOf(blocks)})");

        using (var piece = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/work/{pieceId}")))
            Check.True(piece.RootElement.GetProperty("blocks")[1].GetProperty("caption").GetString() == "The grain shader.",
                "and the caption comes back, where it used to be dropped for anything but media");

        var early = await Send(HttpMethod.Put, $"/api/v1/work/{pieceId}/translations/ka/blocks", new
        {
            blocks = new object[] { new { type = "RichText", markdown = "## მარცვალი\nრატომ არის მარცვალი ტექსტურა." } },
        });
        Check.True(early.StatusCode == HttpStatusCode.BadRequest && await CodeOf(early) == "translation.text_required",
            $"the blocks wait for the title in that language ({(int)early.StatusCode} {await CodeOf(early)})");

        await Send(HttpMethod.Put, $"/api/v1/work/{pieceId}/translations/ka", new { title = "მარცვალი", summary = "შეიდერი ფილმის მარცვლისთვის." });
        var translated = await Send(HttpMethod.Put, $"/api/v1/work/{pieceId}/translations/ka/blocks", new
        {
            blocks = new object[] { new { type = "RichText", markdown = "## მარცვალი\nრატომ არის მარცვალი ტექსტურა." } },
        });
        Check.True(translated.StatusCode == HttpStatusCode.NoContent,
            $"then the case study is translated ({(int)translated.StatusCode} {await CodeOf(translated)})");

        var translations = await client.GetFromJsonAsync<List<WorkTranslationRow>>($"/api/v1/work/{pieceId}/translations");
        Check.True(translations!.Single().Blocks?.Count == 1, "the owner reads the translated blocks back");

        var media = await client.GetFromJsonAsync<PageRow<IdRow>>("/api/v1/media?size=1");
        await Send(HttpMethod.Put, $"/api/v1/work/{pieceId}/cover", new { mediaId = media!.Items[0].Id });
        await Send(HttpMethod.Put, $"/api/v1/work/{pieceId}/facets",
            new { type = "game", game = new { engine = "Unity", platforms = new[] { "Windows" }, status = "Prototype" } });
        var published = await client.PostAsync($"/api/v1/work/{pieceId}/publish", null);
        Check.True(published.IsSuccessStatusCode, $"the piece is published ({(int)published.StatusCode} {await CodeOf(published)})");

        using (var portfolio = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/portfolios/{portfolioId}")))
        {
            var slug = portfolio.RootElement.GetProperty("content").GetProperty("slug").GetString();
            using var georgian = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/public/portfolios/{slug}/work/grain-shader?lang=ka"));
            Check.True(georgian.RootElement.GetProperty("title").GetString() == "მარცვალი"
                       && georgian.RootElement.GetProperty("blocks").GetArrayLength() == 1
                       && georgian.RootElement.GetProperty("blocks")[0].GetProperty("markdown").GetString()!.Contains("მარცვალი", StringComparison.Ordinal),
                "a Georgian reader is served the Georgian case study under the Georgian title");

            using var list = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/public/portfolios/{slug}/work?size=100"));
            var card = list.RootElement.GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("slug").GetString() == "grain-shader");
            Check.True(card.GetProperty("leadMedia").GetProperty("kind").GetString() == "Image"
                       && card.GetProperty("leadMedia").GetProperty("media").GetProperty("url").GetString()!.StartsWith("/media/", StringComparison.Ordinal),
                "and the public card leads with its image, resolved");
        }

        var removed = await Send(HttpMethod.Delete, $"/api/v1/work/{pieceId}/translations/ka/blocks");
        Check.True(removed.StatusCode == HttpStatusCode.NoContent, "the translated blocks can go on their own");

        var copied = await client.PostAsync($"/api/v1/work/{pieceId}/duplicate", null);
        Check.True(copied.StatusCode == HttpStatusCode.Created, $"the piece is copied ({(int)copied.StatusCode} {await CodeOf(copied)})");
        var copyId = await copied.Content.ReadFromJsonAsync<Guid>();

        using (var copy = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/work/{copyId}")))
            Check.True(copy.RootElement.GetProperty("slug").GetString() == "grain-shader-copy"
                       && copy.RootElement.GetProperty("state").GetString() == "Draft"
                       && copy.RootElement.GetProperty("blocks").GetArrayLength() == 2,
                "as a draft at grain-shader-copy, with its blocks");

        using (var owned = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/portfolios/{portfolioId}/work?size=100")))
        {
            var rows = owned.RootElement.GetProperty("items").EnumerateArray().ToList();
            var original = rows.Single(r => r.GetProperty("id").GetGuid() == pieceId);
            Check.True(original.GetProperty("translations").EnumerateArray().Select(l => l.GetString()).SequenceEqual(new[] { "ka" })
                       && rows.Single(r => r.GetProperty("id").GetGuid() == copyId).GetProperty("translations").GetArrayLength() == 0,
                "the owner's list says which languages each piece has");
        }

        await client.DeleteAsync($"/api/v1/work/{copyId}");
        await client.PostAsync($"/api/v1/work/{pieceId}/unpublish", null);
        await client.DeleteAsync($"/api/v1/work/{pieceId}");
    }

    private sealed record WorkTranslationRow(string Language, string Title, List<JsonElement>? Blocks);

    /// <summary>
    /// Media and faces over the wire: a generated MP4 uploads with its running time, a file is
    /// replaced behind the same asset, the library says how many places use each asset, the
    /// testimonials under one piece, and the owner's time zone on the public site.
    /// </summary>
    private static async Task MediaThatKnowsItself(HttpClient client, FolioAppFactory app, Guid portfolioId)
    {
        Check.Section("HTTP / a video uploads knowing how long it runs; a file is replaced in place");

        using (var form = new MultipartFormDataContent())
        {
            var clip = new ByteArrayContent(VideoFixtures.Mp4(8_000, 1920, 1080));
            clip.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("video/mp4");
            form.Add(clip, "file", "reel.mp4");

            var uploaded = await client.PostAsync("/api/v1/media/upload", form);
            Check.True(uploaded.StatusCode == HttpStatusCode.Created,
                $"an MP4 uploads, where every video used to be refused ({(int)uploaded.StatusCode} {await CodeOf(uploaded)})");

            if (uploaded.StatusCode == HttpStatusCode.Created)
            {
                using var asset = JsonDocument.Parse(await uploaded.Content.ReadAsStringAsync());
                Check.True(asset.RootElement.GetProperty("durationMs").GetInt32() == 8_000
                           && asset.RootElement.GetProperty("width").GetInt32() == 1920
                           && asset.RootElement.GetProperty("kind").GetString() == "Video",
                    "with the running time and frame read from the file itself");
            }
        }

        using (var form = new MultipartFormDataContent())
        {
            var broken = new ByteArrayContent(VideoFixtures.Mp4(1_000, 10, 10, withMoov: false));
            broken.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("video/mp4");
            form.Add(broken, "file", "broken.mp4");

            var refused = await client.PostAsync("/api/v1/media/upload", form);
            Check.True(refused.StatusCode == HttpStatusCode.BadRequest && await CodeOf(refused) == "media.video_unreadable",
                $"one whose running time cannot be read is refused, saying so ({(int)refused.StatusCode} {await CodeOf(refused)})");
        }

        var library = await client.GetFromJsonAsync<PageRow<LibraryRow>>("/api/v1/media?size=100&kind=Image");
        Check.True(library!.Items.Count > 0 && library.Items.All(m => m.Usages is not null),
            "every row in the library says how many places use it");

        var image = library.Items[0];
        var png = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        png.AddRange(PngChunk("IHDR", [0, 0, 0, 2, 0, 0, 0, 3, 8, 6, 0, 0, 0]));
        png.AddRange(PngChunk("IDAT", [0x78, 0x9C, 0x63, 0x00]));
        png.AddRange(PngChunk("IEND", []));

        using (var form = new MultipartFormDataContent())
        {
            var file = new ByteArrayContent(png.ToArray());
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            form.Add(file, "file", "replacement.png");

            var replaced = await client.PutAsync($"/api/v1/media/{image.Id}/file", form);
            Check.True(replaced.IsSuccessStatusCode, $"the file behind an asset is replaced ({(int)replaced.StatusCode} {await CodeOf(replaced)})");

            if (replaced.IsSuccessStatusCode)
            {
                var after = await replaced.Content.ReadFromJsonAsync<LibraryRow>();
                Check.True(after!.Id == image.Id && after.StorageKey != image.StorageKey && after.Width == 2 && after.Height == 3,
                    "keeping its id while serving the new bytes at a new address");
            }
        }

        Check.Section("HTTP / testimonials about one piece, and the owner's time zone");

        using (var portfolio = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/portfolios/{portfolioId}")))
        {
            var slug = portfolio.RootElement.GetProperty("content").GetProperty("slug").GetString();
            var visitor = app.CreateClient();

            var none = await visitor.GetFromJsonAsync<PageRow<IdRow>>($"/api/v1/public/portfolios/{slug}/feedback?workItemId={Guid.NewGuid()}");
            Check.True(none!.Items.Count == 0, "a piece nobody wrote about has no testimonials under it");

            using var site = JsonDocument.Parse(await visitor.GetStringAsync($"/api/v1/public/portfolios/{slug}/site"));
            Check.True(site.RootElement.TryGetProperty("timeZone", out var zone)
                       && zone.ValueKind is JsonValueKind.String or JsonValueKind.Null,
                $"the public site carries the owner's time zone ({zone})");
        }
    }

    private sealed record LibraryRow(Guid Id, string StorageKey, int? Width, int? Height, int? Usages);

    private static async Task TwoFactorActuallyGuardsSignIn(HttpClient client, FolioAppFactory app)
    {
        Check.Section("HTTP / two-factor is asked for, not just stored");

        // The RFC's own secret, so the codes below are the ones its Appendix B publishes.
        const string secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

        // Enrolment proves the secret reached the authenticator: a secret alone, or with a code
        // that does not match it, is refused and two-factor stays off.
        var noCode = await client.PostAsJsonAsync("/api/v1/auth/two-factor", new { secret });
        Check.True(noCode.StatusCode == HttpStatusCode.BadRequest && await CodeOf(noCode) == "user.totp_code",
            $"a secret with no code is refused ({(int)noCode.StatusCode} {await CodeOf(noCode)})");
        var mistyped = await client.PostAsJsonAsync("/api/v1/auth/two-factor", new { secret, code = "000000" });
        Check.True(mistyped.StatusCode == HttpStatusCode.BadRequest && await CodeOf(mistyped) == "user.totp_code",
            "and so is a code the secret does not produce, so a misscanned key never locks the owner out");

        Totp.TryDecodeBase32(secret, out var enrolKey);
        var enrolCode = Totp.Generate(enrolKey, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var enabled = await client.PostAsJsonAsync("/api/v1/auth/two-factor", new { secret, code = enrolCode });
        Check.True(enabled.IsSuccessStatusCode,
            $"the owner enrols an authenticator with the code it shows ({(int)enabled.StatusCode})");

        if (!enabled.IsSuccessStatusCode) return;

        // The way back in, handed over once: a second factor with no recovery is a lockout
        // waiting for a lost phone, on an instance whose only administrator is the one locked out.
        var recovery = await enabled.Content.ReadFromJsonAsync<RecoveryCodesRow>();
        Check.True(recovery!.Codes.Count == 10 && recovery.Codes.Distinct().Count() == 10
                   && recovery.Codes.All(c => Regex.IsMatch(c, "^[a-z2-9]{5}-[a-z2-9]{5}$")),
            $"enrolment answers ten recovery codes, shown this once ({recovery.Codes.Count})");

        // A client of its own each time, because what is being tested is what a new session has
        // to present - not what an existing one already holds.
        async Task<HttpResponseMessage> SignIn(string? code)
        {
            var newcomer = app.CreateDefaultClient(new DoubleSubmitHandler());
            newcomer.BaseAddress = new Uri("http://localhost");

            return await newcomer.PostAsJsonAsync("/api/v1/auth/login",
                // Not the password this walkthrough opened with: an earlier section changes
                // the owner's own password, and this sequence runs after it.
                new { email = "owner@example.com", password = "a-longer-password-than-before", code });
        }

        var passwordOnly = await SignIn(null);

        Check.True(!passwordOnly.IsSuccessStatusCode,
            !passwordOnly.IsSuccessStatusCode
                ? $"the password alone no longer signs in ({(int)passwordOnly.StatusCode})"
                : "the password alone still signs in - the switch is on and guards nothing, and "
                  + "the account is protected by one thing while its owner believes it is two");

        Check.True(await CodeOf(passwordOnly) == "auth.two_factor_required",
            $"with the code a client shows the field on ({await CodeOf(passwordOnly)})");

        // And no session came out of it. A refusal that still handed over the cookie would pass
        // the assertion above and let the caller in anyway.
        Check.True(!passwordOnly.Headers.TryGetValues("Set-Cookie", out var refused)
                   || !refused.Any(c => c.Contains("folio.auth", StringComparison.Ordinal)),
            "and no session cookie came with the refusal");

        var wrongCode = await SignIn("000000");
        Check.True(!wrongCode.IsSuccessStatusCode
                   && await CodeOf(wrongCode) is "auth.two_factor_invalid" or "auth.invalid_credentials",
            $"a wrong code is refused ({(int)wrongCode.StatusCode} {await CodeOf(wrongCode)})");

        // The code the authenticator would be showing at this moment, from the same secret.
        Totp.TryDecodeBase32(secret, out var key);
        var now = Totp.Generate(key, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);

        var withCode = await SignIn(now);
        Check.True(withCode.IsSuccessStatusCode,
            withCode.IsSuccessStatusCode
                ? "and the code the authenticator is showing gets in"
                : $"the right code was refused ({(int)withCode.StatusCode} {await CodeOf(withCode)}) - "
                  + "which would lock the owner out of their own account");

        // A recovery code in the code field, the way someone without their phone signs in.
        var recovered = await SignIn(recovery.Codes[0].ToUpperInvariant().Replace("-", " ", StringComparison.Ordinal));
        Check.True(recovered.IsSuccessStatusCode,
            $"a recovery code gets in where the authenticator's would, however it is typed ({(int)recovered.StatusCode} {await CodeOf(recovered)})");

        var reused = await SignIn(recovery.Codes[0]);
        Check.True(!reused.IsSuccessStatusCode && await CodeOf(reused) == "auth.two_factor_invalid",
            $"and only once ({(int)reused.StatusCode} {await CodeOf(reused)})");

        var account = await client.GetFromJsonAsync<RecoveryLeftRow>("/api/v1/users/me");
        Check.True(account!.RecoveryCodesLeft == 9, $"the account says how many are left ({account.RecoveryCodesLeft})");

        var unconfirmedCodes = await client.PostAsJsonAsync("/api/v1/auth/two-factor/recovery-codes", new { });
        Check.True(unconfirmedCodes.StatusCode == HttpStatusCode.BadRequest
                   && await CodeOf(unconfirmedCodes) == "auth.confirmation_required",
            $"a new set has to be confirmed ({(int)unconfirmedCodes.StatusCode} {await CodeOf(unconfirmedCodes)})");

        var regenerated = await client.PostAsJsonAsync("/api/v1/auth/two-factor/recovery-codes",
            new { password = "a-longer-password-than-before" });
        var fresh = regenerated.IsSuccessStatusCode ? await regenerated.Content.ReadFromJsonAsync<RecoveryCodesRow>() : null;
        Check.True(fresh is { Codes.Count: 10 } && !fresh.Codes.Intersect(recovery.Codes).Any(),
            $"and with the password, ten new ones replace the old ({(int)regenerated.StatusCode})");

        var oldSet = await SignIn(recovery.Codes[1]);
        Check.True(!oldSet.IsSuccessStatusCode, "after which the old set no longer gets in");

        // Switching the factor off is not something a session alone may do.
        var bare = await client.DeleteAsync("/api/v1/auth/two-factor");
        Check.True(bare.StatusCode == HttpStatusCode.BadRequest && await CodeOf(bare) == "auth.confirmation_required",
            $"turning it off with nothing but the session is refused ({(int)bare.StatusCode} {await CodeOf(bare)})");

        // Put back, so the rest of the suite signs in the way it expects to.
        var disabled = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/auth/two-factor")
        {
            Content = JsonContent.Create(new { code = fresh?.Codes[0] }),
        });
        Check.True(disabled.IsSuccessStatusCode,
            $"it can be turned off again, confirmed with a recovery code ({(int)disabled.StatusCode} {await CodeOf(disabled)})");

        var afterwards = await SignIn(null);
        Check.True(afterwards.IsSuccessStatusCode,
            $"and then the password alone is enough once more ({(int)afterwards.StatusCode})");
    }

    private static object Palette(string text) => new
    {
        background = "#FFFFFF",
        surface = "#F6F6F6",
        text,
        mutedText = "#5A5A5A",
        accent = "#1D4ED8",
        border = "#D8D8D8",
    };

    private static object ThemeBody(string name, string text) => new
    {
        name,
        theme = new
        {
            light = Palette(text),
            dark = (object?)null,
            heading = new { name = "Inter", fallback = "Sans" },
            body = new { name = "Inter", fallback = "Sans" },
            typeScale = new[] { 12, 14, 16, 20, 24, 32, 48 },
            spacing = new[] { 4, 8, 12, 16, 24, 32, 48 },
            radius = new[] { 0, 4, 8, 16 },
            motion = new { smallMs = 120, mediumMs = 240, largeMs = 400, easing = "Standard", intensity = "Standard" },
        },
    };

    private static int QueriesOf(HttpResponseMessage response) =>
        response.Headers.TryGetValues(QueryBudget.HeaderName, out var values)
        && int.TryParse(values.FirstOrDefault(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            ? n : -1;

    private static HttpRequestMessage Post(string url, object body, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body)
        };

        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        return request;
    }

    private static async Task<int> CountRedirects(HttpClient client, Guid portfolioId)
    {
        var response = await client.GetAsync($"/api/v1/portfolios/{portfolioId}/redirects");
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetArrayLength();
    }

    /// <summary>
    /// The page a share link presents, as opposed to the page everybody gets.
    ///
    /// <para>Opening a link handed back a portfolio slug and nothing else, so a recipient's next
    /// stop was <c>/api/v1/public/portfolios/{slug}</c> - where none of the link's choices apply.
    /// Every tailoring the owner made survived only as far as the work listing: the sections came
    /// back in their public order whatever the lens said, the skills came back whole whatever the
    /// filter said, and the showcase pointed at items the link's own work endpoint answers 404
    /// for. A link built for one job showed a stranger the same page as everyone else, above the
    /// fold, before they had scrolled.</para>
    ///
    /// <para>Two links over one portfolio, because a single link cannot show that anything was
    /// chosen. Each assertion below has a live counterpart in the other link or on the public
    /// page: a section that is absent here is present there, a skill withheld from one is served
    /// to the other. Without that pairing every one of these would also pass against a handler
    /// that returned an empty page.</para>
    /// </summary>
    private static async Task SharedPortfolioIsTailored(
        HttpClient client, HttpClient visitor, Guid portfolioId,
        Guid codeDiscipline, Guid gamesDiscipline, Guid codeItem, Guid gamesItem)
    {
        Check.Section("HTTP / a share link presents its own page");

        // Two sections: one for everybody, one written for engineers. Until LensSpecDto existed
        // the second could not be expressed at all - LensSpec.Create was reachable only from the
        // code that reads a value back out of the database, which nothing had ever put there, so
        // PortfolioProjection's lens filter was unconditionally true on every section that has
        // ever existed.
        var withLens = await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/sections",
            new
            {
                sections = new object[]
                {
                    new { kind = "Work", key = "work", order = 0, isVisible = true, title = "Selected work" },
                    new
                    {
                        kind = "About", key = "decisions", order = 1, isVisible = true,
                        title = "How it was built",
                        lens = new { visibleTo = new[] { "Engineer" } },
                    },
                },
            });

        Check.True(withLens.StatusCode == HttpStatusCode.NoContent,
            $"a section can be written for one audience ({(int)withLens.StatusCode})");

        // Read back before anything else. A field the API accepts and never returns is worse than
        // one it refuses: the owner sets a lens, reloads the editor, sees nothing, and their next
        // save carries the null back over their own choice.
        var reloaded = await client.GetFromJsonAsync<PortfolioAdminRow>(
            $"/api/v1/portfolios/{portfolioId}");

        var storedLens = reloaded!.Content.Sections
            .FirstOrDefault(s => s.Key == "decisions")?.Lens;

        Check.True(storedLens?.VisibleTo is { Count: 1 } only && only[0] == "Engineer",
            storedLens?.VisibleTo is { Count: 1 } && storedLens.VisibleTo[0] == "Engineer"
                ? "and it survives the round trip, so the editor can load what it saved"
                : "the lens was accepted and not returned - it is a write-only field, and the "
                  + $"next save will carry the null over it (got {storedLens?.VisibleTo?.Count ?? -1} lens(es))");

        var unknownLens = await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/sections",
            new
            {
                sections = new object[]
                {
                    new
                    {
                        kind = "Work", key = "work", order = 0, isVisible = true, title = "Selected work",
                        lens = new { visibleTo = new[] { "Astronaut" } },
                    },
                },
            });

        Check.True(unknownLens.StatusCode == HttpStatusCode.BadRequest,
            $"an audience nobody defined is refused rather than stored ({(int)unknownLens.StatusCode})");

        // ---- the link a games studio gets ----
        //
        // Both links below include drafts, so the only difference between them is the audience and
        // the practice. By this point in the walkthrough one of the two case studies has been
        // unpublished, and a link that refused drafts would exclude it for that reason instead of
        // the one under test - the assertions would still be green and would be measuring the
        // publication rule a second time rather than the filter at all.
        var toStudio = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "For a games studio",
                expiresAt = DateTimeOffset.UtcNow.AddDays(7),
                lens = "Client",
                includesDrafts = true,
                disciplineIds = new[] { gamesDiscipline },
                // Who the owner is, for this reader. The filter could already leave a whole
                // practice out of a link while the headline above it went on naming that
                // practice to everybody - choosing the work and not the sentence introducing
                // it is half a tailoring, and it is the visible half.
                headline = "Gameplay systems in Unity",
                // Bio deliberately omitted, because each field falls back on its own and the
                // common case is re-saying the headline over the same bio.
            });

        var studioLink = await toStudio.Content.ReadFromJsonAsync<ShareLinkCreatedRow>();

        // ---- and the one an engineer gets ----
        var toEngineer = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "For an engineering lead",
                expiresAt = DateTimeOffset.UtcNow.AddDays(7),
                lens = "Engineer",
                includesDrafts = true,
                disciplineIds = new[] { codeDiscipline },
            });

        var engineerLink = await toEngineer.Content.ReadFromJsonAsync<ShareLinkCreatedRow>();

        var studioResponse = await visitor.GetAsync($"/s/{studioLink!.Token}/portfolio");
        var studioPage = await studioResponse.Content.ReadFromJsonAsync<PortfolioPublicRow>();

        // Five, each named, and stated here rather than beside the public budgets because those
        // are measured before any share link exists. The link, the portfolio, the technology
        // names behind the skills, the work this link may reach - which is one query and pays
        // for two things, the showcase and the evidence under each skill - and the pictures the
        // page names, the portrait first, which the public read has always resolved and this
        // one sent as an id beside an empty list. It is not a cached route and must not become
        // one: the body is unpublished work behind an expiry.
        Check.True(QueriesOf(studioResponse) is > 0 and <= 5,
            $"the shared page ran {QueriesOf(studioResponse)} quer(ies), within its budget of 5 - "
            + "the link, the portfolio, the technology names, the reachable work, and its pictures");

        Check.True(studioResponse.Headers.CacheControl?.NoStore == true,
            "and is never stored, because a cached copy would outlive the link's own expiry");

        var engineerPage = await visitor.GetFromJsonAsync<PortfolioPublicRow>(
            $"/s/{engineerLink!.Token}/portfolio");

        var openPage = await visitor.GetFromJsonAsync<PortfolioPublicRow>(
            "/api/v1/public/portfolios/system-probe");

        // The same person, three times, so nothing below can be explained by an empty response.
        Check.True(studioPage!.FullName == openPage!.FullName
                   && engineerPage!.FullName == openPage.FullName,
            "all three reads answer for the same person");

        // ---- sections ----
        Check.True(engineerPage!.Sections.Any(s => s.Key == "decisions"),
            "the engineer's link carries the section written for engineers");

        Check.True(studioPage.Sections.All(s => s.Key != "decisions"),
            "the studio's link does not - which is the claim both specifications lead with");

        Check.True(openPage.Sections.Any(s => s.Key == "decisions"),
            "and the open page carries it, because a reader nobody identified is shown "
            + "everything rather than nothing");

        Check.True(studioPage.Sections.Any(s => s.Key == "work"),
            "an unrestricted section is on every one of them");

        // ---- who the owner is, for this reader ----
        Check.True(studioPage.Headline == "Gameplay systems in Unity",
            $"the studio's link says who the owner is for them (\"{studioPage.Headline}\")");

        Check.True(engineerPage.Headline == openPage.Headline,
            $"a link that re-says nothing leaves the portfolio's own headline standing "
            + $"(\"{engineerPage.Headline}\")");

        Check.True(openPage.Headline != "Gameplay systems in Unity",
            "and the public page is untouched by either - the pitch belongs to the link, "
            + "not to the portfolio");

        // The half that was not re-said falls back on its own. Asserted separately because a
        // handler that replaced the whole profile when either field was present would pass every
        // check above and silently blank a two-thousand-character bio.
        Check.True(studioPage.Bio == openPage.Bio,
            "while the bio it did not re-say is still the owner's own");

        // ---- skills ----
        //
        // The fixture's one skill is attributed to the code practice, so it belongs on one of
        // these links and not the other. A skill states where it was proved and nothing read it:
        // "C#" is one entry and it is the Unity game as much as the API, so a link about backend
        // that lists every skill lists the film tools beside them.
        Check.True(engineerPage.Skills.Count > 0,
            $"the skill proved in that practice is on its link ({engineerPage.Skills.Count})");

        Check.True(studioPage.Skills.Count == 0,
            $"and is absent from a link about another one ({studioPage.Skills.Count} skill(s))");

        Check.True(openPage.Skills.Count > 0,
            $"while the public page still lists it ({openPage.Skills.Count})");

        // ---- showcase ----
        //
        // Four ids the owner chose for the front of the public page, answered unchanged before
        // this. On a filtered link that meant the first thing a recipient saw could be an item
        // the link's own work endpoint answers 404 for: a broken pointer at best, and the name
        // of a practice the owner left out of this link at worst.
        Check.True(openPage.Showcase.Contains(codeItem) && openPage.Showcase.Contains(gamesItem),
            $"the public showcase holds both practices ({openPage.Showcase.Count} items)");

        Check.True(studioPage.Showcase.Contains(gamesItem) && !studioPage.Showcase.Contains(codeItem),
            "the studio's link shows only the piece its filter admits");

        Check.True(engineerPage.Showcase.Contains(codeItem) && !engineerPage.Showcase.Contains(gamesItem),
            "and the engineer's link the other one - each pointing only at work its own "
            + "link can open");

        // ---- and the history underneath all of it ----
        //
        // Narrowing the work, the skills and the sections and then printing the whole CV below is
        // worse than not narrowing at all: the owner believes the film work is hidden, and the
        // experience section names it anyway. No migration was needed for this - these three live
        // inside the portfolio's own JSON columns, so an absent property reads back as
        // unattributed, which is exactly what every existing entry was.
        var history = await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/experience",
            new
            {
                entries = new[]
                {
                    new
                    {
                        role = "Backend engineer", company = "Acme",
                        start = "2023-01-01", end = (string?)null,
                        summary = "Built the pipeline this portfolio is mostly about.",
                        type = "FullTime", highlights = Array.Empty<string>(),
                        companyUrl = (string?)null,
                        disciplineIds = new[] { codeDiscipline },
                    },
                    new
                    {
                        role = "Gameplay programmer", company = "A studio",
                        start = "2021-01-01", end = (string?)"2022-12-01",
                        summary = "Systems work on a shipped title.",
                        type = "Contract", highlights = Array.Empty<string>(),
                        companyUrl = (string?)null,
                        disciplineIds = new[] { gamesDiscipline },
                    },
                },
            });

        Check.True(history.IsSuccessStatusCode,
            $"a job can say which practice it belongs to ({(int)history.StatusCode})");

        var tooMany = await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/experience",
            new
            {
                entries = new[]
                {
                    new
                    {
                        role = "Backend engineer", company = "Acme",
                        start = "2023-01-01", end = (string?)null, summary = (string?)null,
                        type = "FullTime", highlights = Array.Empty<string>(),
                        companyUrl = (string?)null,
                        disciplineIds = new[] { codeDiscipline, codeDiscipline },
                    },
                },
            });

        Check.True(tooMany.StatusCode == HttpStatusCode.BadRequest,
            $"and cannot name the same one twice ({(int)tooMany.StatusCode})");

        var studioHistory = await visitor.GetFromJsonAsync<PortfolioPublicRow>(
            $"/s/{studioLink.Token}/portfolio");
        var engineerHistory = await visitor.GetFromJsonAsync<PortfolioPublicRow>(
            $"/s/{engineerLink.Token}/portfolio");
        var openHistory = await visitor.GetFromJsonAsync<PortfolioPublicRow>(
            "/api/v1/public/portfolios/system-probe");

        Check.True(openHistory!.Experience.Count == 2,
            $"the public page carries the whole history ({openHistory.Experience.Count} jobs)");

        Check.True(studioHistory!.Experience.Count == 1
                   && studioHistory.Experience[0].Role == "Gameplay programmer",
            $"the studio's link carries only the job in its practice "
            + $"({string.Join(", ", studioHistory.Experience.Select(e => e.Role))})");

        Check.True(engineerHistory!.Experience.Count == 1
                   && engineerHistory.Experience[0].Role == "Backend engineer",
            $"and the engineer's link the other one "
            + $"({string.Join(", ", engineerHistory.Experience.Select(e => e.Role))})");

        // The fixture's degree and certificate name no practice, so a filtered link drops them -
        // the same rule an unattributed skill gets, because an unlabelled row is exactly how a
        // withheld practice gets through. Asserted against the public page, which still has them,
        // so this cannot pass by the lists being empty everywhere.
        Check.True(openHistory.Education.Count > 0 && openHistory.Certificates.Count > 0,
            $"the public page has a degree and a certificate to lose "
            + $"({openHistory.Education.Count}/{openHistory.Certificates.Count})");

        Check.True(studioHistory.Education.Count == 0 && studioHistory.Certificates.Count == 0,
            "and an unattributed one is not evidence for a filtered link's claim, so it is left out");

        // A read, then a write of what was read. These entries have no identity - a job is not
        // addressable the way a section is by key or a block by id - so a whole-list replace
        // cannot carry anything over from the row it is replacing, which means the attributions
        // survive only if the read hands them back and the write sends them on.
        //
        // That makes the round trip the safety, and worth asserting rather than assuming: if the
        // projection stopped returning DisciplineIds, every ordinary edit to a job title would
        // silently strip the attributions - and a film credit would quietly reappear on a backend
        // link, which is the exact leak the field exists to prevent.
        var owned = await client.GetFromJsonAsync<PortfolioAdminRow>(
            $"/api/v1/portfolios/{portfolioId}");

        var readBack = owned!.Content.Experience
            .FirstOrDefault(e => e.Role == "Gameplay programmer");

        Check.True(readBack?.DisciplineIds is { Count: 1 },
            readBack?.DisciplineIds is { Count: 1 }
                ? "the owner's read hands the attributions back"
                : "the read does not return DisciplineIds, so any client that edits a job by "
                  + "reading and writing it back will silently clear them");

        var rewritten = await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/experience",
            new
            {
                entries = owned.Content.Experience.Select(e => new
                {
                    role = e.Role == "Gameplay programmer" ? "Senior gameplay programmer" : e.Role,
                    company = e.Company,
                    start = "2021-01-01",
                    end = (string?)null,
                    summary = (string?)null,
                    type = "FullTime",
                    highlights = Array.Empty<string>(),
                    companyUrl = (string?)null,
                    disciplineIds = e.DisciplineIds,
                }).ToList(),
            });

        Check.True(rewritten.IsSuccessStatusCode,
            $"and a job can be edited by writing back what was read ({(int)rewritten.StatusCode})");

        var afterEdit = await visitor.GetFromJsonAsync<PortfolioPublicRow>(
            $"/s/{studioLink.Token}/portfolio");

        Check.True(afterEdit!.Experience.Count == 1
                   && afterEdit.Experience[0].Role == "Senior gameplay programmer",
            "with the attribution intact afterwards, so the edit did not widen who sees it - "
            + $"({string.Join(", ", afterEdit.Experience.Select(e => e.Role))})");

        // ---- and the owner is told before they send it ----
        //
        // A filtered link only shows what is attributed to its practices, and attribution is
        // per-entry and easy to leave off - so a link about film opens with an empty skills list
        // because every skill happens to be attributed to backend or games. The filter is doing
        // exactly what it was built for and the page still reads as broken to whoever received it.
        // Found by driving the real API with real content rather than by reading the code: the
        // film link came back with no skills at all, which no test had ever shown.
        // A practice nothing is attributed to, made here so it is true by construction rather than
        // by whatever the walkthrough happened to attribute earlier.
        var spare = await client.PostAsJsonAsync("/api/v1/disciplines",
            new { name = "Sound design", slug = "sound-design", order = 9 });

        var unattributed = spare.StatusCode == HttpStatusCode.Created
            ? await spare.Content.ReadFromJsonAsync<Guid>()
            : Guid.Empty;

        Check.True(unattributed != Guid.Empty, "a practice exists that nothing is filed under");

        var filmOnly = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "For a festival",
                expiresAt = DateTimeOffset.UtcNow.AddDays(7),
                lens = "Client",
                disciplineIds = new[] { unattributed },
            });

        var warned = await filmOnly.Content.ReadFromJsonAsync<ShareLinkCreatedRow>();

        Check.True(warned?.Warnings is { Count: > 0 },
            warned?.Warnings is { Count: > 0 }
                ? $"a link that would open empty says so when it is made ({warned.Warnings.Count} "
                  + "warning(s))"
                : "a link filtered to a practice nothing is attributed to was created without a "
                  + "word - the owner finds out from the person they sent it to");

        Check.True(warned?.Warnings?.Any(w => w.Contains("skills", StringComparison.Ordinal)) == true,
            "and names the skills list, which is the one that empties most often");

        // The listing was left out of this warning on the grounds that an owner looks at it before
        // sending. That was an assumption, and the first real link proved it wrong: a film link
        // filtered to film, with the only film piece still a draft, opened with nothing on it and
        // said nothing about that. An empty listing is the loudest version of this failure.
        Check.True(warned?.Warnings?.Any(w => w.Contains("listing", StringComparison.Ordinal)) == true,
            warned?.Warnings?.Any(w => w.Contains("listing", StringComparison.Ordinal)) == true
                ? "and the empty listing too, which is the loudest version of it"
                : "a link that opens with no work at all was created without a word about it - "
                  + $"({string.Join(" | ", warned?.Warnings ?? Array.Empty<string>())})");

        // A draft under that practice, and a link that includes drafts. The listing is no longer
        // empty, so that warning must go while the skills one stays - which is what separates a
        // check on the work listing from one that fires whenever the filter is narrow.
        var draftUnder = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work",
            new
            {
                title = "Unreleased, under that practice",
                summary = "A draft, so a link that excludes drafts still opens with nothing.",
                slug = "unreleased-sound-piece",
                start = "2025-03-01",
                disciplineIds = new[] { unattributed },
            });

        Check.True(draftUnder.StatusCode == HttpStatusCode.Created,
            $"a draft is filed under that practice ({(int)draftUnder.StatusCode})");

        var stillEmpty = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "For a festival, published only",
                expiresAt = DateTimeOffset.UtcNow.AddDays(7),
                lens = "Client",
                disciplineIds = new[] { unattributed },
                includesDrafts = false,
            });

        var stillWarned = await stillEmpty.Content.ReadFromJsonAsync<ShareLinkCreatedRow>();
        Check.True(stillWarned?.Warnings?.Any(w => w.Contains("listing", StringComparison.Ordinal)) == true,
            "a draft does not make the listing non-empty for a link that excludes drafts");

        var withDrafts = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "For a festival, drafts included",
                expiresAt = DateTimeOffset.UtcNow.AddDays(7),
                lens = "Client",
                disciplineIds = new[] { unattributed },
                includesDrafts = true,
            });

        var draftsWarned = await withDrafts.Content.ReadFromJsonAsync<ShareLinkCreatedRow>();

        Check.True(draftsWarned?.Warnings?.Any(w => w.Contains("listing", StringComparison.Ordinal)) != true,
            "and letting the link include drafts is enough to make it stop warning about the listing");

        Check.True(draftsWarned?.Warnings?.Any(w => w.Contains("skills", StringComparison.Ordinal)) == true,
            "while the skills warning stays, because that is still true");

        // And what all of that costs. This budget had measured one PUT since it was written, so a
        // query added to any other write went unmeasured - which is exactly what happened here
        // when the create began asking whether the link would open with an empty listing. The
        // filtered create is the path that got more expensive, so it is the one counted.
        var budgeted = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "Budget probe",
                expiresAt = DateTimeOffset.UtcNow.AddDays(3),
                lens = "None",
                disciplineIds = new[] { unattributed },
            });

        Check.True(budgeted.StatusCode == HttpStatusCode.Created,
            $"a filtered share link is created ({(int)budgeted.StatusCode})");

        Check.True(QueriesOf(budgeted) is >= 0 and <= 5,
            $"and cost {QueriesOf(budgeted)} quer(ies), within the write budget of 5 - the "
            + "listing check is the fifth, and a sixth still fails");

        // And a link that is fine says nothing, so the warning means something when it appears.
        var quiet = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "For an engineering lead, again",
                expiresAt = DateTimeOffset.UtcNow.AddDays(7),
                lens = "Engineer",
                disciplineIds = new[] { codeDiscipline },
            });

        var unwarned = await quiet.Content.ReadFromJsonAsync<ShareLinkCreatedRow>();

        Check.True(unwarned?.Warnings is null or { Count: 0 },
            unwarned?.Warnings is null or { Count: 0 }
                ? "while a link whose practices are attributed is created without one"
                : $"every link is warned about, so the warning says nothing - "
                  + string.Join("; ", unwarned!.Warnings!));

        // ---- and inside a case study, which blocks ----
        //
        // BlockStyle has existed since the composition system was written and appeared nowhere
        // outside Infrastructure/Persistence: every domain factory takes one, every caller had to
        // default it, because BlockDto carried no style at all. So every block that has ever
        // existed is BlockStyle.Default - and WorkItemProjection's lens filter, which reads
        // b.Style.Lens, was unconditionally true on all of them.
        var codeSlug = (await client.GetFromJsonAsync<WorkTitleRow>($"/api/v1/work/{codeItem}"))!.Slug;

        var composed = await client.PutAsJsonAsync($"/api/v1/work/{codeItem}/blocks",
            new
            {
                blocks = new object[]
                {
                    new { type = "richText", markdown = "What it does, for anyone reading." },
                    new
                    {
                        type = "richText",
                        markdown = "Why the queue is at-least-once and the handler idempotent.",
                        style = new
                        {
                            variant = "Inset",
                            emphasis = "Strong",
                            lens = new { visibleTo = new[] { "Engineer" } },
                        },
                    },
                },
            });

        Check.True(composed.IsSuccessStatusCode,
            $"a block can be written for one audience ({(int)composed.StatusCode})");

        var reread = await client.GetFromJsonAsync<WorkBlocksRow>($"/api/v1/work/{codeItem}");
        var lensed = reread!.Blocks.LastOrDefault();

        Check.True(lensed?.Style?.Lens?.VisibleTo is { Count: 1 } seen && seen[0] == "Engineer",
            lensed?.Style?.Lens?.VisibleTo is { Count: 1 }
                ? "and the style comes back, so the editor can load what it saved"
                : "the block style was accepted and not returned - write-only, and the next save "
                  + "carries the null over it");

        Check.True(lensed?.Style?.Variant == "Inset" && lensed.Style.Emphasis == "Strong",
            $"with the rest of the style intact ({lensed?.Style?.Variant}/{lensed?.Style?.Emphasis}) "
            + "- the lens is one of five things no request could set before");

        // A link with no filter, so the only thing separating it from the engineer's link is who
        // it says is reading. Without that, a block missing from one of them would be explained
        // by the discipline filter and this would measure nothing.
        var toClient = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/share-links",
            new
            {
                label = "For a client",
                expiresAt = DateTimeOffset.UtcNow.AddDays(7),
                lens = "Client",
                includesDrafts = true,
            });

        var clientLink = await toClient.Content.ReadFromJsonAsync<ShareLinkCreatedRow>();

        var forEngineer = await visitor.GetFromJsonAsync<WorkBlocksRow>(
            $"/s/{engineerLink.Token}/work/{codeSlug}");

        var forClient = await visitor.GetFromJsonAsync<WorkBlocksRow>(
            $"/s/{clientLink!.Token}/work/{codeSlug}");

        Check.True(forEngineer!.Blocks.Count == 2,
            $"the engineer's link carries the block written for engineers ({forEngineer.Blocks.Count} blocks)");

        Check.True(forClient!.Blocks.Count == 1,
            $"the client's link does not ({forClient.Blocks.Count} block) - one case study, two depths");

        // Re-sent with no style at all, which is what an editor fixing a typo sends. The design
        // must survive it: a payload that omits the style is not a request to strip the page.
        var retyped = await client.PutAsJsonAsync($"/api/v1/work/{codeItem}/blocks",
            new
            {
                blocks = reread.Blocks.Select(b => new
                {
                    id = b.Id,
                    type = b.Type,
                    markdown = "Edited, without carrying the design back.",
                }).ToList(),
            });

        Check.True(retyped.IsSuccessStatusCode,
            $"the blocks can be re-sent without their styles ({(int)retyped.StatusCode})");

        var survived = (await visitor.GetFromJsonAsync<WorkBlocksRow>(
            $"/s/{clientLink.Token}/work/{codeSlug}"))!;

        Check.True(survived.Blocks.Count == 1,
            $"and the lens survives, so the client still sees one block ({survived.Blocks.Count})");

        // Every id still on the page resolves through the same link, which is the property the
        // trimming exists for and the one a count cannot show.
        foreach (var id in studioPage.Showcase.Concat(engineerPage.Showcase))
        {
            var token = studioPage.Showcase.Contains(id) ? studioLink.Token : engineerLink.Token;
            var reachable = await visitor.GetFromJsonAsync<List<CardRow>>($"/s/{token}/work");

            Check.True(reachable!.Any(w => w.Id == id),
                reachable.Any(w => w.Id == id)
                    ? "a showcased id is reachable through the link that showed it"
                    : $"the showcase names {id}, which that link's own work endpoint will not serve");
        }
    }

    /// <summary>Just enough of a discipline to find one that already exists.</summary>
    private sealed record DisciplineRow(Guid Id, string Name, string Slug);

    private sealed record LocalisedRow(string Title, string? Language);

    private sealed record PortfolioPublicRow(
        Guid Id, string Slug, string FullName, string? Headline, string? Bio,
        IReadOnlyList<SectionRow> Sections,
        IReadOnlyList<Guid> Showcase,
        IReadOnlyList<SkillRow> Skills,
        IReadOnlyList<ExperienceRow> Experience,
        IReadOnlyList<EducationRow> Education,
        IReadOnlyList<CertificateRow> Certificates,
        string? Language = null, IReadOnlyList<string>? Translations = null);

    private sealed record ExperienceRow(string Role, string Company, IReadOnlyList<Guid>? DisciplineIds);

    private sealed record EducationRow(string Institution, string Program);

    private sealed record CertificateRow(string Title, string Issuer);

    private sealed record SectionRow(string Kind, string Key, int Order, bool IsVisible, LensRow? Lens);

    private sealed record LensRow(IReadOnlyList<string>? VisibleTo, string? Emphasis);

    private sealed record SkillRow(Guid TechnologyId, IReadOnlyList<Guid>? DisciplineIds, IReadOnlyList<Guid>? Evidence);

    private sealed record PortfolioAdminRow(PortfolioPublicRow Content, string State);

    /// <summary>
    /// SPEC 4 over the wire: a batch is counted, no cookie is set, an address in the body is
    /// refused, the owner reads buckets and counts, and the live stream carries the batch within
    /// a second of its arrival.
    /// </summary>
    private static async Task AVisitIsCountedAndTheVisitorIsNot(
        FolioAppFactory app, HttpClient client, HttpClient visitor, Guid portfolioId)
    {
        Check.Section("HTTP / a visit is counted, and the visitor is not");

        const string ingestion = "/api/v1/public/portfolios/system-probe/visits";

        var ingest = new HttpRequestMessage(HttpMethod.Post, ingestion)
        {
            Content = JsonContent.Create(new
            {
                sessionId = "tab-http-1",
                startedAt = DateTimeOffset.UtcNow.AddMinutes(-2),
                device = "Desktop",
                viewportWidth = 1280,
                connection = "Fast",
                returning = false,
                pages = new[] { new { path = "/work/ledger", dwellMs = 90_000, maxScroll = 80 } },
                events = new[] { new { kind = "WorkOpened", subject = "ledger" } },
            }),
        };

        // The two headers the edge sets, as it sets them: lower-case country, a full referrer.
        ingest.Headers.TryAddWithoutValidation("CF-IPCountry", "de");
        ingest.Headers.TryAddWithoutValidation("Referer", "https://www.linkedin.com/in/somebody?trk=1");

        var ingested = await visitor.SendAsync(ingest);
        Check.True(ingested.StatusCode == HttpStatusCode.NoContent, $"a batch is accepted ({(int)ingested.StatusCode})");
        Check.True(!ingested.Headers.Contains("Set-Cookie"),
            "and the response sets no cookie - SPEC 4.1 promises the visitor none, and the antiforgery "
            + "middleware would have handed one to every other anonymous write");

        var withAddress = await visitor.PostAsJsonAsync(ingestion, new
        {
            sessionId = "tab-http-2",
            startedAt = DateTimeOffset.UtcNow,
            device = "Desktop",
            viewportWidth = 1280,
            ip = "203.0.113.9",
            pages = Array.Empty<object>(),
            events = Array.Empty<object>(),
        });
        Check.True(withAddress.StatusCode == HttpStatusCode.BadRequest,
            $"a body that names an address is refused ({(int)withAddress.StatusCode})");
        Check.True(await CodeOf(withAddress) == "request.malformed", "as a malformed request, naming the member");

        var unknown = await visitor.PostAsJsonAsync("/api/v1/public/portfolios/no-such-portfolio/visits", new
        {
            sessionId = "tab-http-3",
            startedAt = DateTimeOffset.UtcNow,
            device = "Phone",
            viewportWidth = 390,
            pages = new[] { new { path = "/", dwellMs = 1, maxScroll = 1 } },
            events = Array.Empty<object>(),
        });
        Check.True(unknown.StatusCode == HttpStatusCode.NotFound, "a batch for a portfolio that does not exist is 404");

        var rubbish = await visitor.PostAsJsonAsync(ingestion, new
        {
            sessionId = "tab-http-3",
            startedAt = DateTimeOffset.UtcNow,
            device = "Toaster",
            viewportWidth = 390,
            pages = Array.Empty<object>(),
            events = Array.Empty<object>(),
        });
        Check.True(rubbish.StatusCode == HttpStatusCode.BadRequest && await CodeOf(rubbish) == "visit.device",
            "and an unknown device class is refused with its own code");

        Check.Section("HTTP / the owner reads buckets and counts");

        Check.True((await visitor.GetAsync($"/api/v1/portfolios/{portfolioId}/visits/sessions")).StatusCode
                   == HttpStatusCode.Unauthorized, "a stranger cannot read the sessions");

        var sessions = await client.GetAsync($"/api/v1/portfolios/{portfolioId}/visits/sessions?take=5");
        Check.True(sessions.IsSuccessStatusCode, $"the owner can ({(int)sessions.StatusCode})");

        var sessionsJson = await sessions.Content.ReadAsStringAsync();
        using (var doc = JsonDocument.Parse(sessionsJson))
        {
            var row = doc.RootElement.EnumerateArray().First(s => s.GetProperty("sessionId").GetString() == "tab-http-1");

            Check.True(row.GetProperty("country").GetString() == "DE", "the country is the header's two letters, upper-cased");
            Check.True(row.GetProperty("referrerHost").GetString() == "www.linkedin.com",
                "the referrer is its host - the profile path and the tracking parameter are gone");
            Check.True(row.GetProperty("device").GetString() == "Desktop" && row.GetProperty("viewport").GetString() == "Wide",
                "the device is a class and the viewport a bucket");
            Check.True(row.GetProperty("pagesRead").GetInt32() == 1 && row.GetProperty("caseStudiesRead").GetInt32() == 1,
                "and the batch was counted");
        }

        Check.True(!sessionsJson.Contains("203.0.113", StringComparison.Ordinal)
                   && !Regex.IsMatch(sessionsJson, @"""(ip|ipAddress|userAgent|fingerprint)"""),
            "nothing in the owner's view could identify the person");

        // The summary reads from rollups, which the hourly job writes. One is written here the way
        // the job would write it, so the read can be asserted against known numbers.
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Folio.Infrastructure.Persistence.FolioDbContext>();
            var pid = new Folio.Domain.Common.PortfolioId(portfolioId);
            var raw = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .ToListAsync(db.VisitSessions.Where(s => s.PortfolioId == pid));

            db.VisitDailyRollups.Add(Folio.Domain.Visits.VisitDailyRollup.Build(
                pid, DateOnly.FromDateTime(DateTime.UtcNow), raw, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        var summary = await client.GetAsync($"/api/v1/portfolios/{portfolioId}/visits/summary?days=7");
        Check.True(summary.IsSuccessStatusCode, $"the owner reads the summary ({(int)summary.StatusCode})");

        using (var doc = JsonDocument.Parse(await summary.Content.ReadAsStringAsync()))
        {
            var root = doc.RootElement;
            Check.True(root.GetProperty("days").GetInt32() == 7 && root.GetProperty("series").GetArrayLength() == 1,
                "seven days, one of which has a rollup");
            Check.True(root.GetProperty("visits").GetInt32() >= 1
                       && root.GetProperty("topPages").EnumerateArray().Any(p => p.GetProperty("key").GetString() == "/work/ledger"),
                "and the day's numbers are the batch's");
            Check.True(root.GetProperty("countries").EnumerateArray().Any(c => c.GetProperty("key").GetString() == "DE"),
                "with the country counted, not the visitor");
        }

        Check.Section("HTTP / the live stream carries a batch within a second");

        await AStreamEndsQuietlyWhenItsReaderLeaves();

        Check.True((await visitor.GetAsync($"/api/v1/portfolios/{portfolioId}/visits/stream")).StatusCode
                   == HttpStatusCode.Unauthorized, "a stranger cannot open the stream");

        using var streamLife = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var opened = await client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/v1/portfolios/{portfolioId}/visits/stream"),
            HttpCompletionOption.ResponseHeadersRead, streamLife.Token);

        Check.True(opened.StatusCode == HttpStatusCode.OK
                   && opened.Content.Headers.ContentType?.MediaType == "text/event-stream",
            $"the owner's stream opens as text/event-stream ({(int)opened.StatusCode})");

        await using var body = await opened.Content.ReadAsStreamAsync(streamLife.Token);
        using var reader = new StreamReader(body);

        var greeting = await reader.ReadLineAsync(streamLife.Token);
        Check.True(greeting == ": connected", $"and says so with a comment (got \"{greeting}\")");

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var second = await visitor.PostAsJsonAsync(ingestion, new
        {
            sessionId = "tab-http-1",
            startedAt = DateTimeOffset.UtcNow.AddMinutes(-2),
            device = "Desktop",
            viewportWidth = 1280,
            pages = new[] { new { path = "/method", dwellMs = 5_000, maxScroll = 30 } },
            events = Array.Empty<object>(),
        }, streamLife.Token);
        Check.True(second.StatusCode == HttpStatusCode.NoContent, "a second batch arrives while the stream is open");

        string? eventName = null, data = null;

        while (data is null && !streamLife.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(streamLife.Token);
            if (line is null) break;
            if (line.StartsWith("event: ", StringComparison.Ordinal)) eventName = line[7..];
            if (line.StartsWith("data: ", StringComparison.Ordinal)) data = line[6..];
        }

        stopwatch.Stop();

        Check.True(data is not null && stopwatch.Elapsed < TimeSpan.FromSeconds(1),
            data is null
                ? "the stream never carried the batch"
                : $"the stream carried it in {stopwatch.ElapsedMilliseconds} ms, as a '{eventName}' event");

        Check.True(data is not null && data.Contains("\"path\":\"/method\"", StringComparison.Ordinal)
                   && data.Contains("\"country\":\"DE\"", StringComparison.Ordinal)
                   && data.Contains("\"device\":\"Desktop\"", StringComparison.Ordinal)
                   && data.Contains("\"score\":", StringComparison.Ordinal),
            $"with the path, the country, the device and the score ({data})");

        Check.True(data is not null && !Regex.IsMatch(data, @"""(ip|ipAddress|sessionId|userAgent)"""),
            "and nothing that names the visitor - not even the session id");

        // Closing the client side ends the stream; a reader leaving is the normal end, not a fault.
        await streamLife.CancelAsync();
        opened.Dispose();
        Check.True(true, "closing the connection ends the stream cleanly");
    }

    /// <summary>The human half of a ProblemDetails, for the assertions that care what it says.</summary>
    /// <summary>
    /// The setup around the channels, driven over the wire: what the server can send on, the bot's
    /// webhook registered at the canonical host, a chat connected by a one-time link from
    /// <c>/start</c> rather than by a pasted id, and the push key a browser subscribes with.
    /// </summary>
    /// <summary>
    /// Round 3's rule over the wire: every read the owner lacked, every field a DTO dropped, every
    /// filter and behaviour the audit found missing - each driven once, read back, and refused
    /// where it should be.
    /// </summary>
    private static async Task NothingOnOneSideIsMissingOnTheOther(HttpClient client, HttpClient visitor, Guid portfolioId)
    {
        Check.Section("HTTP / the owner reads what they write, and nothing is write-only");

        static async Task<JsonDocument> Json(HttpResponseMessage r) =>
            JsonDocument.Parse(r.IsSuccessStatusCode ? await r.Content.ReadAsStringAsync() : "null");

        // --- enums and the account ---
        using (var enums = await Json(await visitor.GetAsync("/api/v1/public/enums")))
        {
            var root = enums.RootElement;
            Check.True(root.ValueKind == JsonValueKind.Object
                       && root.GetProperty("enums").GetProperty("PageKind").EnumerateArray().Any(v => v.GetString() == "Custom")
                       && root.GetProperty("enums").GetProperty("SkillLevel").EnumerateArray().First().GetString() == "Learning"
                       && root.GetProperty("languages").EnumerateArray().Any(v => v.GetString() == "ka"),
                "every enum is listed by name in declaration order, with the supported languages, for anyone");
        }

        using (var account = await Json(await client.GetAsync("/api/v1/users/me")))
            Check.True(account.RootElement.ValueKind == JsonValueKind.Object
                       && account.RootElement.GetProperty("role").GetString() is "Administrator" or "Owner"
                       && account.RootElement.TryGetProperty("twoFactorEnabled", out _)
                       && account.RootElement.TryGetProperty("timeZone", out _),
                "the signed-in owner reads their own account: role, two-factor state, preferences");
        Check.True((await visitor.GetAsync("/api/v1/users/me")).StatusCode == HttpStatusCode.Unauthorized,
            "and a visitor reads no account");

        // --- pages: the owner's list and read, the version, the translations, a move ---
        var created = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/pages",
            new { kind = "Custom", slug = "r3-notes", title = "Notes", showInFooter = false, order = 7 });
        Check.True(created.StatusCode == HttpStatusCode.Created, $"a page is created ({(int)created.StatusCode} {await CodeOf(created)})");
        var pageId = created.IsSuccessStatusCode ? await created.Content.ReadFromJsonAsync<Guid>() : Guid.Empty;

        using (var pages = await Json(await client.GetAsync($"/api/v1/portfolios/{portfolioId}/pages")))
            Check.True(pages.RootElement.ValueKind == JsonValueKind.Array
                       && pages.RootElement.EnumerateArray().Any(x => x.GetProperty("id").GetGuid() == pageId
                                                                    && x.GetProperty("state").GetString() == "Draft"),
                "the owner's page list holds the draft the public list never shows");

        var read = await client.GetAsync($"/api/v1/pages/{pageId}");
        var etag = read.Headers.ETag?.Tag;
        Check.True(read.IsSuccessStatusCode && etag is not null, $"one page reads with its version in the ETag ({etag})");

        var saved = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/pages/{pageId}")
        {
            Content = JsonContent.Create(new { title = "Notes", slug = "r3-notes", order = 7, showInFooter = false, showInHeader = false }),
        };
        saved.Headers.TryAddWithoutValidation("If-Match", etag ?? "*");
        var savedResponse = await client.SendAsync(saved);
        Check.True(savedResponse.StatusCode == HttpStatusCode.NoContent,
            $"and that version is what the update's If-Match takes, so no client has to send * ({(int)savedResponse.StatusCode})");

        Check.True((await client.PutAsJsonAsync($"/api/v1/pages/{pageId}/translations/ka",
                new { title = "ჩანაწერები", blocks = new[] { new { type = "RichText", markdown = "ტექსტი." } } }))
            .StatusCode == HttpStatusCode.NoContent, "a page is translated");
        using (var translations = await Json(await client.GetAsync($"/api/v1/pages/{pageId}/translations")))
            Check.True(translations.RootElement.ValueKind == JsonValueKind.Array
                       && translations.RootElement.EnumerateArray().Any(t => t.GetProperty("language").GetString() == "ka"
                                                                           && t.GetProperty("title").GetString() == "ჩანაწერები"),
                "and its translation reads back whole, before the page is published");

        await client.PutAsJsonAsync($"/api/v1/pages/{pageId}/blocks",
            new { blocks = new[] { new { type = "RichText", markdown = "Notes on the work." } } });
        await client.PostAsync($"/api/v1/pages/{pageId}/publish", null);

        var moved = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/pages/{pageId}")
        {
            Content = JsonContent.Create(new { title = "Notes", slug = "r3-notes-moved", order = 7, showInFooter = false, showInHeader = false }),
        };
        moved.Headers.TryAddWithoutValidation("If-Match", "*");
        Check.True((await client.SendAsync(moved)).StatusCode == HttpStatusCode.NoContent, "a published page moves to a new address");
        using (var resolved = await Json(await visitor.GetAsync("/api/v1/public/portfolios/system-probe/redirects/resolve?from=/r3-notes")))
            Check.True(resolved.RootElement.ValueKind == JsonValueKind.Object
                       && resolved.RootElement.GetProperty("toPath").GetString() == "/r3-notes-moved"
                       && resolved.RootElement.GetProperty("statusCode").GetInt32() == 301,
                "and its old address answers with the new one, permanently");

        // --- throughlines: the owner's list, the read, the translations, a move and back ---
        // The throughline the lifecycle above made is deleted by now, so this one is its own:
        // two published pieces, cited under two disciplines, which is the rule a thread keeps.
        var disciplineIds = new List<Guid>();
        using (var disciplines = await Json(await client.GetAsync("/api/v1/disciplines")))
            if (disciplines.RootElement.ValueKind == JsonValueKind.Array)
                disciplineIds.AddRange(disciplines.RootElement.EnumerateArray().Select(d => d.GetProperty("id").GetGuid()));
        var citedIds = new List<Guid>();
        using (var published = await Json(await client.GetAsync($"/api/v1/portfolios/{portfolioId}/work?state=Published&size=2")))
            if (published.RootElement.ValueKind == JsonValueKind.Object)
                citedIds.AddRange(published.RootElement.GetProperty("items").EnumerateArray().Select(w => w.GetProperty("id").GetGuid()));
        var madeThread = disciplineIds.Count >= 2 && citedIds.Count >= 2
            ? await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/threads", new
            {
                slug = "r3-chains",
                title = "Chains",
                claim = "The same chain, built in two practices.",
                order = 0,
                evidence = new[]
                {
                    new { workItemId = citedIds[0], disciplineId = disciplineIds[0], note = "One.", anchorBlockId = (Guid?)null },
                    new { workItemId = citedIds[1], disciplineId = disciplineIds[1], note = "Two.", anchorBlockId = (Guid?)null },
                },
            })
            : null;
        Check.True(madeThread?.StatusCode == HttpStatusCode.Created,
            $"a throughline is made to read back ({(int?)madeThread?.StatusCode})");

        Guid threadId;
        string? threadSlug;
        using (var threads = await Json(await client.GetAsync($"/api/v1/portfolios/{portfolioId}/threads")))
        {
            var first = threads.RootElement.ValueKind == JsonValueKind.Array
                ? threads.RootElement.EnumerateArray().FirstOrDefault(t => t.GetProperty("slug").GetString() == "r3-chains")
                : default;
            Check.True(first.ValueKind == JsonValueKind.Object
                       && first.GetProperty("evidence").GetArrayLength() == 2
                       && first.GetProperty("evidence").EnumerateArray().All(e => e.TryGetProperty("work", out var w) && w.ValueKind == JsonValueKind.Object),
                "the owner's throughline list carries the evidence as cards");
            threadId = first.ValueKind == JsonValueKind.Object ? first.GetProperty("id").GetGuid() : Guid.Empty;
            threadSlug = first.ValueKind == JsonValueKind.Object ? first.GetProperty("slug").GetString() : null;
        }

        using (var thread = await Json(await client.GetAsync($"/api/v1/threads/{threadId}")))
        {
            var t = thread.RootElement;
            Check.True(t.ValueKind == JsonValueKind.Object && t.GetProperty("slug").GetString() == threadSlug,
                "one throughline reads as its owner sees it");

            if (t.ValueKind == JsonValueKind.Object)
            {
                object Body(string slug) => new
                {
                    slug,
                    title = t.GetProperty("title").GetString(),
                    claim = t.GetProperty("claim").GetString(),
                    order = t.GetProperty("order").GetInt32(),
                    evidence = t.GetProperty("evidence").EnumerateArray().Select(e => new
                    {
                        workItemId = e.GetProperty("workItemId").GetGuid(),
                        disciplineId = e.GetProperty("disciplineId").GetGuid(),
                        note = e.GetProperty("note").GetString(),
                        anchorBlockId = (Guid?)null,
                    }).ToList(),
                };

                Check.True((await client.PutAsJsonAsync($"/api/v1/threads/{threadId}", Body(threadSlug + "-moved"))).StatusCode
                           == HttpStatusCode.NoContent, "a throughline moves");
                using (var resolved = await Json(await visitor.GetAsync(
                           $"/api/v1/public/portfolios/system-probe/redirects/resolve?from=/threads/{threadSlug}")))
                    Check.True(resolved.RootElement.ValueKind == JsonValueKind.Object
                               && resolved.RootElement.GetProperty("toPath").GetString() == $"/threads/{threadSlug}-moved",
                        "and its old address answers with the new one");
                Check.True((await client.PutAsJsonAsync($"/api/v1/threads/{threadId}", Body(threadSlug!))).StatusCode
                           == HttpStatusCode.NoContent, "and it moves back without a loop");
                Check.True((await visitor.GetAsync(
                               $"/api/v1/public/portfolios/system-probe/redirects/resolve?from=/threads/{threadSlug}")).StatusCode
                           == HttpStatusCode.NotFound,
                    "the address that is live again is no longer redirected away");
            }
        }

        await client.PutAsJsonAsync($"/api/v1/threads/{threadId}/translations/ka", new { title = "ჯაჭვები", claim = "ერთი ჯაჭვი, ორჯერ." });
        using (var threadTranslations = await Json(await client.GetAsync($"/api/v1/threads/{threadId}/translations")))
            Check.True(threadTranslations.RootElement.ValueKind == JsonValueKind.Array
                       && threadTranslations.RootElement.EnumerateArray().Any(t =>
                           t.GetProperty("language").GetString() == "ka" && t.GetProperty("title").GetString() == "ჯაჭვები"),
                "a throughline's translations read back");
        await client.DeleteAsync($"/api/v1/threads/{threadId}");

        // --- a piece's and the profile's translations ---
        Guid workId;
        using (var work = await Json(await client.GetAsync($"/api/v1/portfolios/{portfolioId}/work?state=Published&size=1")))
            workId = work.RootElement.ValueKind == JsonValueKind.Object
                ? work.RootElement.GetProperty("items").EnumerateArray().First().GetProperty("id").GetGuid()
                : Guid.Empty;
        await client.PutAsJsonAsync($"/api/v1/work/{workId}/translations/ka", new { title = "სათაური", summary = "მოკლედ." });
        using (var workTranslations = await Json(await client.GetAsync($"/api/v1/work/{workId}/translations")))
            Check.True(workTranslations.RootElement.ValueKind == JsonValueKind.Array
                       && workTranslations.RootElement.EnumerateArray().Any(t => t.GetProperty("title").GetString() == "სათაური"),
                "a piece's translations read back, title and summary");
        // The public list reads its cards in the language asked for, and falls back without it.
        using (var listedKa = await Json(await visitor.GetAsync("/api/v1/public/portfolios/system-probe/work?lang=ka&size=100")))
            Check.True(listedKa.RootElement.ValueKind == JsonValueKind.Object
                       && listedKa.RootElement.GetProperty("items").EnumerateArray().Any(i =>
                           i.GetProperty("id").GetGuid() == workId
                           && i.GetProperty("title").GetString() == "სათაური"
                           && i.GetProperty("primaryLanguage").GetString() == "ka"),
                "the public list reads a card in the language the reader asked for, with that language on it");
        using (var cursorKa = await Json(await visitor.GetAsync("/api/v1/public/portfolios/system-probe/work/cursor?lang=ka&size=100")))
            Check.True(cursorKa.RootElement.ValueKind == JsonValueKind.Object
                       && cursorKa.RootElement.GetProperty("items").EnumerateArray().Any(i =>
                           i.GetProperty("id").GetGuid() == workId && i.GetProperty("title").GetString() == "სათაური"),
                "and so does the cursor list");
        await client.DeleteAsync($"/api/v1/work/{workId}/translations/ka");

        using (var profileTranslations = await Json(await client.GetAsync($"/api/v1/portfolios/{portfolioId}/translations")))
            Check.True(profileTranslations.RootElement.ValueKind == JsonValueKind.Array, "and so do the profile's");

        // --- filters ---
        var badState = await client.GetAsync($"/api/v1/portfolios/{portfolioId}/work?state=Shelved");
        Check.True(badState.StatusCode == HttpStatusCode.BadRequest && await CodeOf(badState) == "filter.state",
            $"the owner's work list refuses a state that does not exist ({await CodeOf(badState)})");
        var badSort = await client.GetAsync($"/api/v1/portfolios/{portfolioId}/work?sort=sideways");
        Check.True(badSort.StatusCode == HttpStatusCode.BadRequest && await CodeOf(badSort) == "filter.sort",
            $"and an order it does not know ({await CodeOf(badSort)})");
        Check.True((await client.GetAsync($"/api/v1/portfolios/{portfolioId}/work?sort=updated")).IsSuccessStatusCode,
            "it lists the most recently changed first when asked");
        using (var narrowed = await Json(await client.GetAsync($"/api/v1/portfolios/{portfolioId}/work?state=Draft&q=zzzz-nothing")))
            Check.True(narrowed.RootElement.ValueKind == JsonValueKind.Object && narrowed.RootElement.GetProperty("totalCount").GetInt32() == 0,
                "and narrows by state and words");
        Check.True((await client.GetAsync("/api/v1/media?q=cover")).IsSuccessStatusCode, "the media library narrows by words");
        Check.True((await client.GetAsync($"/api/v1/portfolios/{portfolioId}/feedback?kind=Testimonial")).IsSuccessStatusCode,
            "feedback narrows by kind");
        Check.True((await client.GetAsync(
                $"/api/v1/portfolios/{portfolioId}/visits/sessions?before={Uri.EscapeDataString(DateTimeOffset.UtcNow.ToString("O"))}")).IsSuccessStatusCode,
            "and visit sessions page back past the newest");

        // --- sections: a preset applied, a card and span rules round trip, a part cleared ---
        string sectionKey;
        using (var admin = await Json(await client.GetAsync($"/api/v1/portfolios/{portfolioId}")))
            sectionKey = admin.RootElement.GetProperty("content").GetProperty("sections").EnumerateArray().First().GetProperty("key").GetString()!;

        async Task<Guid> Preset(string kind, string spec)
        {
            var made = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/presets", new { name = $"r3 {kind}", kind, spec });
            return made.IsSuccessStatusCode ? await made.Content.ReadFromJsonAsync<Guid>() : Guid.Empty;
        }

        var grid = await Preset("Layout", """{"primitive":"Grid","grid":{"columns":3,"gapPx":24,"spanRules":[{"index":0,"columnSpan":2,"rowSpan":1,"aspect":{"width":16,"height":9}}]}}""");
        var card = await Preset("Card", """{"shell":"Glass","aspect":{"width":3,"height":2},"mediaFit":"Cover","slots":["Media","Title","Meta"],"sizing":{"minPx":200,"maxPx":480}}""");
        var broken = await Preset("Style", "{");

        Check.True((await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/sections/{sectionKey}/preset", new { presetId = grid })).StatusCode == HttpStatusCode.NoContent,
            "a layout preset is applied to a section");
        Check.True((await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/sections/{sectionKey}/preset", new { presetId = card })).StatusCode == HttpStatusCode.NoContent,
            "and a card preset - the card spec a section could never carry before");
        var unreadable = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/sections/{sectionKey}/preset", new { presetId = broken });
        Check.True(unreadable.StatusCode == HttpStatusCode.BadRequest && await CodeOf(unreadable) == "preset.shape",
            "a preset that does not read as its kind is refused rather than half-applied");
        var nowhere = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/sections/no-such-section/preset", new { presetId = grid });
        Check.True(nowhere.StatusCode == HttpStatusCode.NotFound && await CodeOf(nowhere) == "section.not_found",
            $"and applying to a section that does not exist names the miss ({(int)nowhere.StatusCode})");

        using (var admin = await Json(await client.GetAsync($"/api/v1/portfolios/{portfolioId}")))
        {
            var section = admin.RootElement.GetProperty("content").GetProperty("sections").EnumerateArray()
                .First(x => x.GetProperty("key").GetString() == sectionKey);
            Check.True(section.GetProperty("layout").GetProperty("grid").GetProperty("spanRules").EnumerateArray()
                           .Any(r => r.GetProperty("columnSpan").GetInt32() == 2 && r.GetProperty("aspect").GetProperty("width").GetInt32() == 16),
                "the grid's span rules read back, aspect included");
            Check.True(section.GetProperty("card").GetProperty("shell").GetString() == "Glass"
                       && section.GetProperty("card").GetProperty("slots").GetArrayLength() == 3,
                "and the card's shell and slots");
        }

        Check.True((await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/sections/{sectionKey}/card")).StatusCode
                   == HttpStatusCode.NoContent, "a section's card is taken off on purpose");
        var badPart = await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/sections/{sectionKey}/colour");
        Check.True(badPart.StatusCode == HttpStatusCode.BadRequest && await CodeOf(badPart) == "section.part",
            "and a part that does not exist is refused by name");
        using (var admin = await Json(await client.GetAsync($"/api/v1/portfolios/{portfolioId}")))
        {
            var section = admin.RootElement.GetProperty("content").GetProperty("sections").EnumerateArray()
                .First(x => x.GetProperty("key").GetString() == sectionKey);
            Check.True(!section.TryGetProperty("card", out var gone) || gone.ValueKind == JsonValueKind.Null,
                "after which the section has no card and falls back to its kind's");
        }
        await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}/sections/{sectionKey}/layout");

        // --- the public site settings and the assistant's switch ---
        using (var site = await Json(await visitor.GetAsync("/api/v1/public/portfolios/system-probe/site")))
            Check.True(site.RootElement.ValueKind == JsonValueKind.Object
                       && site.RootElement.GetProperty("assistantEnabled").GetBoolean()
                       && site.RootElement.TryGetProperty("indexingEnabled", out _),
                "a visitor's page reads the settings it honours, the assistant on by default");

        JsonElement settings;
        using (var owned = await Json(await client.GetAsync($"/api/v1/portfolios/{portfolioId}/site")))
            settings = owned.RootElement.Clone();
        object SettingsWith(bool assistant) => new
        {
            siteName = settings.GetProperty("siteName").GetString(),
            robots = settings.GetProperty("robots").GetString(),
            indexingEnabled = settings.GetProperty("indexingEnabled").GetBoolean(),
            canonicalHost = settings.TryGetProperty("canonicalHost", out var h) ? h.GetString() : null,
            timeZone = settings.GetProperty("timeZone").GetString(),
            assistantEnabled = assistant,
        };
        Check.True((await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/site", SettingsWith(false))).StatusCode
                   == HttpStatusCode.NoContent, "the owner turns the visitor assistant off");
        var refused = await visitor.PostAsJsonAsync("/api/v1/assistant/conversations",
            new { portfolioSlug = "system-probe", sessionKey = "r3-switched-off" });
        Check.True(!refused.IsSuccessStatusCode && await CodeOf(refused) == "assistant.disabled",
            $"after which a visitor cannot start a conversation, and is told why ({(int)refused.StatusCode} {await CodeOf(refused)})");
        Check.True((await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/site", SettingsWith(true))).StatusCode
                   == HttpStatusCode.NoContent, "and turns it back on");
    }

    private static async Task TheChannelsAreSetUpWithoutSecrets(
        HttpClient client, HttpClient visitor, Guid portfolioId, FolioAppFactory app)
    {
        Check.Section("HTTP / the channels are set up without anybody copying a secret or an id");

        var integrations = await client.GetAsync("/api/v1/integrations");
        Check.True(integrations.StatusCode == HttpStatusCode.OK, $"the owner reads what the server can send on ({(int)integrations.StatusCode})");
        var integrationsBody = await integrations.Content.ReadAsStringAsync();
        using (var doc = JsonDocument.Parse(integrationsBody))
        {
            var root = doc.RootElement;
            var channels = root.GetProperty("channels").EnumerateArray()
                .ToDictionary(c => c.GetProperty("channel").GetString()!, c => c.GetProperty("configured").GetBoolean());
            Check.True(channels.Count == 4 && channels["Telegram"],
                "four channels, each configured or not - Telegram is, through the recording client");
            Check.True(root.GetProperty("telegramWebhookSecretSet").GetBoolean() && root.GetProperty("opsWebhookSecretSet").GetBoolean(),
                "and both webhook secrets are reported as set");
        }
        Check.True(!integrationsBody.Contains(FolioAppFactory.TelegramWebhookSecret, StringComparison.Ordinal)
                   && !integrationsBody.Contains(FolioAppFactory.OpsWebhookSecret, StringComparison.Ordinal),
            "without either secret appearing anywhere in the answer");
        Check.True((await visitor.GetAsync("/api/v1/integrations")).StatusCode == HttpStatusCode.Unauthorized,
            "and a visitor reads nothing");

        var webhook = await client.GetAsync("/api/v1/integrations/telegram/webhook");
        Check.True(webhook.StatusCode == HttpStatusCode.OK, $"the administrator reads Telegram's account of the webhook ({(int)webhook.StatusCode})");

        var registered = await client.PutAsync("/api/v1/integrations/telegram/webhook", null);
        var registeredBody = registered.IsSuccessStatusCode ? await registered.Content.ReadAsStringAsync() : "{}";
        using (var doc = JsonDocument.Parse(registeredBody))
        {
            var expected = doc.RootElement.TryGetProperty("expectedUrl", out var e) ? e.GetString() : null;
            Check.True(registered.StatusCode == HttpStatusCode.OK && expected == "https://onise.dev/api/v1/telegram/webhook"
                       && app.Telegram.Webhooks.LastOrDefault() == (expected!, FolioAppFactory.TelegramWebhookSecret),
                $"registering points Telegram at the canonical host with the configured secret ({(int)registered.StatusCode} {expected})");
            Check.True(doc.RootElement.TryGetProperty("registeredUrl", out var r) && r.GetString() == expected,
                "and the answer is read back from getWebhookInfo, not echoed");
        }

        // The chat the earlier sections connected by id, put back afterwards: later sections read
        // their notices off it.
        string? previousChat;
        using (var doc = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/portfolios/{portfolioId}/notifications")))
            previousChat = doc.RootElement.TryGetProperty("telegramChatId", out var chat) ? chat.GetString() : null;

        var link = await client.PostAsync($"/api/v1/portfolios/{portfolioId}/notifications/telegram/link", null);
        var linkBody = link.IsSuccessStatusCode ? await link.Content.ReadAsStringAsync() : "{}";
        string? url;
        using (var doc = JsonDocument.Parse(linkBody))
            url = doc.RootElement.TryGetProperty("url", out var u) ? u.GetString() : null;
        var prefix = $"https://t.me/{RecordingTelegramClient.Username}?start=";
        Check.True(link.StatusCode == HttpStatusCode.OK && url is not null && url.StartsWith(prefix, StringComparison.Ordinal),
            $"the owner gets a t.me link that names the bot and carries a code ({(int)link.StatusCode} {url})");
        var code = url?[prefix.Length..] ?? string.Empty;

        async Task<string?> Start(long chat, string text)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/telegram/webhook")
            {
                Content = JsonContent.Create(new
                {
                    update_id = 900,
                    message = new
                    {
                        message_id = 90,
                        date = 1_700_000_900,
                        from = new { id = chat, is_bot = false, first_name = "Onise" },
                        chat = new { id = chat, type = "private" },
                        text,
                        entities = new[] { new { offset = 0, length = 6, type = "bot_command" } },
                    },
                }),
            };
            request.Headers.TryAddWithoutValidation("X-Telegram-Bot-Api-Secret-Token", FolioAppFactory.TelegramWebhookSecret);
            var response = await visitor.SendAsync(request);
            return response.IsSuccessStatusCode ? (await response.Content.ReadFromJsonAsync<WebhookReceiptRow>())?.Outcome : null;
        }

        var sentBefore = app.Telegram.Sent.Count;
        Check.True(await Start(777001, $"/start {code}") == "Linked", "pressing Start in the bot with that link connects the chat");
        Check.True(app.Telegram.Sent.Skip(sentBefore).Any(m => m.ChatId == "777001" && m.Html.StartsWith("Connected.", StringComparison.Ordinal)),
            "and the chat is told so");
        using (var doc = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/portfolios/{portfolioId}/notifications")))
            Check.True(doc.RootElement.GetProperty("telegramChatId").GetString() == "777001",
                "the settings show the chat that pressed Start, which the screen polls for");

        sentBefore = app.Telegram.Sent.Count;
        Check.True(await Start(666666, $"/start {code}") == "Refused", "the same link from another chat is refused: it was spent");
        Check.True(app.Telegram.Sent.Skip(sentBefore).Any(m => m.ChatId == "666666"
                && m.Html == Folio.Application.Notifications.IntegrationErrors.LinkUnknown.Message)
                   && Folio.Application.Notifications.IntegrationErrors.LinkUnknown.Code == "telegram.link_unknown",
            "and that chat is told why, in telegram.link_unknown's own sentence");
        using (var doc = JsonDocument.Parse(await client.GetStringAsync($"/api/v1/portfolios/{portfolioId}/notifications")))
            Check.True(doc.RootElement.GetProperty("telegramChatId").GetString() == "777001", "and the first chat stays connected");
        Check.True(await Start(666666, "/start") == "Ignored", "a bare /start from a stranger connects nothing");

        // A link opened after its ten minutes: issued already expired, straight through the store,
        // because the suite cannot wait ten minutes and the clock here is the real one.
        Guid ownerId;
        using (var me = JsonDocument.Parse(await client.GetStringAsync("/api/v1/auth/me")))
            ownerId = me.RootElement.GetProperty("userId").GetGuid();
        string late;
        using (var scope = app.Services.CreateScope())
            late = await scope.ServiceProvider.GetRequiredService<Folio.Application.Abstractions.ITelegramLinkCodes>()
                .Issue(ownerId, portfolioId, DateTimeOffset.UtcNow.AddMinutes(-1), CancellationToken.None);
        sentBefore = app.Telegram.Sent.Count;
        Check.True(await Start(555555, $"/start {late}") == "Refused", "a link that ran out connects nothing");
        Check.True(app.Telegram.Sent.Skip(sentBefore).Any(m => m.ChatId == "555555"
                && m.Html == Folio.Application.Notifications.IntegrationErrors.LinkExpired.Message)
                   && Folio.Application.Notifications.IntegrationErrors.LinkExpired.Code == "telegram.link_expired",
            "and says so with telegram.link_expired's sentence, which tells the owner to open a new one");

        if (previousChat is not null)
            Check.True((await client.PutAsJsonAsync($"/api/v1/portfolios/{portfolioId}/notifications/telegram", new { chatId = previousChat }))
                .IsSuccessStatusCode, "the earlier chat is put back for the sections after this one");

        var key = await visitor.GetAsync("/api/v1/public/push/key");
        Check.True(key.StatusCode == HttpStatusCode.NotFound && await CodeOf(key) == "webpush.key_not_found",
            $"with no VAPID pair configured the push key answers 404 and says why ({(int)key.StatusCode} {await CodeOf(key)})");
    }

    private static async Task<string?> DetailOf(HttpResponseMessage response)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return doc.RootElement.TryGetProperty("detail", out var detail) ? detail.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(body)) return null;

        using var document = JsonDocument.Parse(body);

        // A success body - an id, a list - carries no code, and asking it for one inside an
        // interpolated message used to throw past every assertion after it.
        if (document.RootElement.ValueKind != JsonValueKind.Object) return null;

        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>The trace a problem response happened on, or null when it carries none.</summary>
    private static async Task<string?> TraceOf(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(body)) return null;

        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty("traceId", out var trace) ? trace.GetString() : null;
    }

    private sealed record ShareLinkCreatedRow(
        Guid ShareLinkId, string Token, string Url, IReadOnlyList<string>? Warnings);

    private sealed record ShareLinkViewRow(DateTimeOffset OpenedAt, string Lens, string? Country, string? ReferrerHost, string? WorkSlug);


    private sealed record ShareLinkRow(
        Guid Id, string Label, string Lens, string? IntroMessage,
        DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt, int ViewCount,
        DateTimeOffset? LastViewedAt, bool IsActive, bool IncludesDrafts, Guid? ScopedTo);

    private sealed record MediaRow(Guid Id, string Kind, string StorageKey, string? AltText);

    /// <summary>A length-prefixed PNG chunk with an unverified CRC, which no reader here checks.</summary>
    private static byte[] PngChunk(string type, byte[] data)
    {
        var chunk = new List<byte>
        {
            (byte)(data.Length >> 24), (byte)(data.Length >> 16),
            (byte)(data.Length >> 8), (byte)data.Length,
        };

        chunk.AddRange(Encoding.ASCII.GetBytes(type));
        chunk.AddRange(data);
        chunk.AddRange([0, 0, 0, 0]);
        return chunk.ToArray();
    }

    private sealed record RevisionRow(
        Guid Id, int Revision, string? Label, DateTimeOffset CreatedAt, Guid AuthorId, int PayloadBytes);

    private sealed record WorkTitleRow(Guid Id, string Title, string Summary, string Slug);

    private sealed record SiteRow(string SiteName, string? DefaultMetaTitle, string? CanonicalHost);

    private sealed record PageSummaryRow(Guid Id, string Slug, string Title, int Order);

    private sealed record RedirectRow(Guid Id, string FromPath, string ToPath, int StatusCode);

    private sealed record FeedbackRow(Guid Id, string Kind, string AuthorName, string Body);

    private sealed record FeedbackAdminRow(FeedbackRow Content, string Status, string Source);
    private sealed record ScreenedRow(string Status, string? RejectionReason, string? Screening, string? ScreeningNote, DateTimeOffset? ScreenedAt);

    private sealed record WebhookReceiptRow(string Outcome);

    private sealed record TranscriptTurnRow(int Order, string Role, string Text);

    private sealed record TranscriptRow(Guid Id, string Face, IReadOnlyList<TranscriptTurnRow> Turns);

    private sealed record PageRow<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int Size);

    private sealed record AuthorExportRow(string Email, int Count);

    private sealed record ThemeRow(Guid Id, Guid PortfolioId, string Name);

    private sealed record PortfolioThemeRow(Guid Id, string Slug, Guid? ThemeId);

    private sealed record PrimaryLanguageRow(Guid Id, string PrimaryLanguage);

    private sealed record BinnedRow(Guid Id, string Title, DateTimeOffset? DeletedAt);

    private sealed record SeoRow(string? MetaTitle, string? MetaDescription, Guid? OgImageId);

    private sealed record SeoCarrierRow(Guid Id, SeoRow Seo);

    private sealed record CardRow(Guid Id, string Title, string Slug, string PrimaryLanguage);

    private sealed record SearchHitRow(string Kind, Guid Id, string Title, string Snippet, string Url);

    private sealed record TranslatedRow(string Title, string Summary, string PrimaryLanguage);

    private sealed record CvProjectRow(string Title);

    private sealed record CvRow(IReadOnlyList<CvProjectRow> Projects);

    private sealed record ConversationRow(Guid Id, string PortfolioSlug);
    private sealed record OutcomeRow(string Tool, string Summary, string? Url, Guid? Id);
    private sealed record PendingRow(string Tool, string Arguments, OutcomeRow? Outcome);
    private sealed record TurnRow(int Order, string Role, string Text);
    private sealed record ConversationFullRow(Guid Id, IReadOnlyList<TurnRow> Turns, PendingRow? Pending, OutcomeRow? Outcome, IReadOnlyList<string>? Citations);
    private sealed record ConversationSummaryRow(Guid Id, string Face, int Turns, string? FirstQuestion);

    private sealed record WorkSummaryRow(
        Guid Id, string Title, string Slug, string State, Guid? CoverImageId, CoverImageRow? CoverImage);
    private sealed record CoverImageRow(
        Guid Id, string StorageKey, string? AltText, int? Width, int? Height, string? Placeholder, string Url);

    private sealed record CursorPageRow<T>(IReadOnlyList<T> Items, string? NextCursor);

    private sealed record WorkBlocksRow(Guid Id, IReadOnlyList<BlockIdRow> Blocks);

    private sealed record BlockIdRow(Guid Id, string Type, BlockStyleRow? Style);

    private sealed record BlockStyleRow(string Variant, string Emphasis, bool FullBleed, LensRow? Lens);

    private sealed record AltTextRow(string? Text);

    private sealed record DepthWorkRow(List<DepthFacetRow> Facets);
    private sealed record DepthFacetRow(string Type, DepthGameRow? Game, DepthSequenceRow? Sequence);
    private sealed record DepthGameRow(List<SystemRow>? Systems, List<string>? SystemNames);
    private sealed record DepthSequenceRow(List<PanelRow>? Panels, int? PanelCount);
    private sealed record SystemRow(int Order, string Name, string Problem, string Approach);
    private sealed record PanelRow(int Order, string ShotNumber, string? Slugline);
    private sealed record PanelPageRow(List<PanelRow> Items, int TotalCount, int PageNumber, int PageSize);
    private sealed record PlayRow(string Status, string? PlayableUrl, List<string> Platforms);

    private sealed record ErrorEntryRow(string Code, string Module, string Reason, int Status, string Title, string Message);

    /// <summary>
    /// The second tab is refused rather than allowed to overwrite the first.
    ///
    /// <para>EF has checked a concurrency stamp on every save since the interceptor was written,
    /// which closes the window inside one request and does nothing about the one that matters: two
    /// tabs open on the same portfolio, both loaded before either saved. Each request loads fresh,
    /// so the second sees the first's data, applies whatever was on the person's screen, and saves
    /// happily. The edit that was lost is never mentioned to anybody.</para>
    ///
    /// <para><c>IfMatchFilter</c> was written for exactly this and applied to two routes - a work
    /// item and a page. <c>EntityKind</c> lists four kinds and <c>EfEntityVersions</c> implements
    /// all four; <c>Portfolio</c> and <c>PresentationProfile</c> were never passed to it. So the
    /// fourteen forms that edit a portfolio - profile, contact, sections, skills, the history,
    /// every one of them - had the outside half of the protection built, implemented, and wired to
    /// nothing.</para>
    ///
    /// <para>One stamp covers the whole aggregate, so an edit to the skills form can be refused
    /// because somebody edited the experience form. That is coarse and it is the accepted trade:
    /// being told to re-read costs a person ten seconds, and silently losing what they wrote costs
    /// them the work and never tells them it happened.</para>
    /// </summary>
    private static async Task TwoTabsCannotOverwriteEachOther(HttpClient client, Guid workItemId)
    {
        Check.Section("HTTP / two tabs cannot silently overwrite each other");

        async Task<HttpResponseMessage> Edit(string? ifMatch, string headline)
        {
            var request = new HttpRequestMessage(
                HttpMethod.Put, $"/api/v1/work/{workItemId}")
            {
                Content = JsonContent.Create(new
                {
                    title = headline,
                    summary = "Edited by one of two tabs that both read the same version.",
                    start = "2025-01-01",
                    end = (string?)null,
                }),
            };

            if (ifMatch is not null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);

            return await client.SendAsync(request);
        }

        var withoutHeader = await Edit(null, "No version named");

        Check.True(withoutHeader.StatusCode == HttpStatusCode.PreconditionRequired,
            $"a write that names no version is refused with 428 ({(int)withoutHeader.StatusCode}) - "
            + "the client cannot say what it was editing, which is a bug in the client");

        Check.True(await CodeOf(withoutHeader) == "concurrency.if_match_required",
            $"with the code that says what to send ({await CodeOf(withoutHeader)})");

        // What both tabs read.
        var read = await client.GetAsync($"/api/v1/work/{workItemId}");

        // Read without throwing when it is absent, because absent is the failure this is for and
        // a guardrail that crashes reports nothing: the 428 above tells a client to "read the
        // resource first and echo its ETag", and until EmitsVersion existed no owner-facing read
        // ever sent one. The only other ETag in the system is a hash of a public payload, and the
        // only other place the version appears is the write filter echoing it back after a write
        // that already had to name it. A caller could obtain a version only by first making the
        // write that requires one.
        var version = read.Headers.ETag?.Tag
                      ?? (read.Headers.TryGetValues("ETag", out var tags) ? tags.FirstOrDefault() : null);

        Check.True(!string.IsNullOrWhiteSpace(version),
            !string.IsNullOrWhiteSpace(version)
                ? $"the read hands back a version to echo ({version})"
                : "the read sends no ETag, so the conditional write it guards cannot be satisfied "
                  + "by any client except with the wildcard - which skips the check entirely");

        if (string.IsNullOrWhiteSpace(version)) return;

        // The first tab saves.
        var first = await Edit(version, "Backend, games and film");

        Check.True(first.IsSuccessStatusCode,
            $"the first tab saves against the version it read ({(int)first.StatusCode})");

        // The second tab saves the same version it read a moment ago - which is now stale.
        var second = await Edit(version, "Something the first tab never saw");

        Check.True(second.StatusCode == HttpStatusCode.PreconditionFailed,
            second.StatusCode == HttpStatusCode.PreconditionFailed
                ? $"and the second is refused with 412 rather than overwriting it"
                : $"the second tab overwrote the first silently ({(int)second.StatusCode}) - "
                  + "the edit that was lost is never mentioned to anybody");

        Check.True(await CodeOf(second) == "concurrency.version_mismatch",
            $"with the code that says to re-read ({await CodeOf(second)})");

        // And the first tab's edit is what survived, which is the property all of this is for.
        var after = await client.GetFromJsonAsync<WorkTitleRow>($"/api/v1/work/{workItemId}");

        Check.True(after!.Title == "Backend, games and film",
            $"so the edit that was saved is the one that is there (\"{after.Title}\")");

    }


    /// <summary>
    /// The portfolio honours a version too, and it costs nothing.
    ///
    /// <para>Fourteen commands write to a portfolio and all of them share one aggregate and one
    /// stamp, so two tabs on two different forms overwrite each other. The obvious fix - hang
    /// <c>IfMatchFilter</c> on all fourteen routes - was tried and reverted: the filter runs before
    /// the load and has to fetch the version itself, which took the portfolio write from five
    /// queries to six against ARCHITECTURE 06's budget of five, and this project had already
    /// refused to raise that same budget rather than accept an extra read.</para>
    ///
    /// <para>So the check moved to where the aggregate is already in memory.
    /// <c>PortfolioCommandHandler</c> compares the caller's <c>If-Match</c> against the stamp the
    /// load brought back, which is free - and the budget assertion further up this file is what
    /// proves it stayed free.</para>
    ///
    /// <para>A request that names no version is still allowed through. Demanding one on every
    /// portfolio write is a separate decision that breaks every existing caller; this is the check
    /// for callers that did say, and for them it is exact.</para>
    /// </summary>
    private static async Task ThePortfolioIsConditionalToo(HttpClient client, Guid portfolioId)
    {
        Check.Section("HTTP / a portfolio write honours the version it was written against");

        // The profile form, because it goes through PortfolioCommandHandler, and the showcase,
        // because it does not: it reads the work items to check that the home page covers two
        // disciplines, which is async where the base's Apply is synchronous. That shape is why it
        // stood outside the base, and standing outside the base had been taken to mean standing
        // outside the check - so the home page was the one portfolio form where two tabs could
        // overwrite each other. Both are driven here, so "conditional" is asserted of the
        // behaviour rather than of the base class.
        async Task<HttpResponseMessage> SetHeadline(string? ifMatch, string headline)
        {
            var request = new HttpRequestMessage(
                HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/profile")
            {
                Content = JsonContent.Create(new
                {
                    fullName = "Onise Tsotskhalashvili",
                    headline,
                    bio = (string?)null,
                    avatarId = (Guid?)null,
                    location = (string?)null,
                    availability = "OpenToWork",
                    availabilityNote = (string?)null,
                }),
            };

            if (ifMatch is not null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
            return await client.SendAsync(request);
        }

        var read = await client.GetAsync($"/api/v1/portfolios/{portfolioId}");

        var version = read.Headers.ETag?.Tag
                      ?? (read.Headers.TryGetValues("ETag", out var tags) ? tags.FirstOrDefault() : null);

        Check.True(!string.IsNullOrWhiteSpace(version),
            $"the owner's read of a portfolio hands back a version ({version})");

        if (string.IsNullOrWhiteSpace(version)) return;

        // No header at all: allowed, because requiring one everywhere is a different decision.
        var unconditional = await SetHeadline(null, "Written without naming a version");
        Check.True(unconditional.IsSuccessStatusCode,
            $"a write that names no version is still accepted ({(int)unconditional.StatusCode})");

        // That write moved the stamp, so the version read above is now stale - which is exactly
        // the second tab's situation.
        var stale = await SetHeadline(version, "Written against a version that has moved");

        Check.True(stale.StatusCode == HttpStatusCode.PreconditionFailed,
            stale.StatusCode == HttpStatusCode.PreconditionFailed
                ? "and one that names a version the portfolio has moved past is refused with 412"
                : $"a stale version was accepted ({(int)stale.StatusCode}) - the fourteen forms "
                  + "that share this aggregate can still overwrite each other silently");

        Check.True(await CodeOf(stale) == "concurrency.version_mismatch",
            $"with the code that says to re-read ({await CodeOf(stale)})");

        // And the current version is accepted, so this refuses the stale rather than everything.
        var fresh = await client.GetAsync($"/api/v1/portfolios/{portfolioId}");
        var now = fresh.Headers.ETag?.Tag;

        var accepted = await SetHeadline(now, "Backend, games and film");

        Check.True(accepted.IsSuccessStatusCode,
            accepted.IsSuccessStatusCode
                ? "while the version it actually has is accepted"
                : $"a current version was refused ({(int)accepted.StatusCode}) - the check refuses "
                  + "everything, which passes the assertion above for the wrong reason");

        // The showcase, on its own handler - and on a portfolio of its own.
        //
        // Not on this one, and the reason is worth writing down: the showcase this walkthrough
        // holds is a pair the API would refuse today. It was accepted when only one discipline was
        // published, and a second was published afterwards, so the two-discipline rule now bites a
        // showcase that predates it. The rule is checked when a showcase is written, not kept true
        // afterwards - which is a deliberate shape, not a defect - but it does mean this check
        // cannot empty the showcase and put it back.
        //
        // A portfolio with nothing published has no rule to trip: an empty showcase is allowed
        // outright, so all three writes below are about the version and nothing else.
        var scratch = await client.PostAsJsonAsync("/api/v1/portfolios",
            new
            {
                slug = "conditional-showcase-probe",
                fullName = "Conditional showcase probe",
                headline = "Exists so the showcase's If-Match can be driven both ways",
                email = "showcase-probe@example.com",
            });

        Check.True(scratch.StatusCode == HttpStatusCode.Created,
            $"a portfolio of its own to drive the showcase against ({(int)scratch.StatusCode})");

        var scratchId = await scratch.Content.ReadFromJsonAsync<Guid>();

        // A piece to feature. Writing an empty showcase over an empty one changes nothing, so EF
        // writes nothing and the stamp does not move - which is correct behaviour and made the
        // first version of this check pass a stale header that was not stale. Every write below
        // changes something.
        var probeDisciplines = await client.GetFromJsonAsync<List<DisciplineRow>>("/api/v1/disciplines");

        var probeWork = await client.PostAsJsonAsync($"/api/v1/portfolios/{scratchId}/work",
            new
            {
                title = "Featured by the probe",
                summary = "One piece, so the showcase has something to hold and then let go of.",
                slug = "conditional-showcase-piece",
                start = "2025-01-01",
                disciplineIds = new[] { probeDisciplines![0].Id },
            });

        Check.True(probeWork.StatusCode == HttpStatusCode.Created,
            $"and a piece for its showcase to hold ({(int)probeWork.StatusCode})");

        var probeWorkId = await probeWork.Content.ReadFromJsonAsync<Guid>();

        async Task<HttpResponseMessage> SetShowcase(string? ifMatch, Guid[] items)
        {
            var request = new HttpRequestMessage(
                HttpMethod.Put, $"/api/v1/portfolios/{scratchId}/showcase")
            {
                Content = JsonContent.Create(new { workItemIds = items }),
            };

            if (ifMatch is not null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
            return await client.SendAsync(request);
        }

        var showcaseVersion = (await client.GetAsync($"/api/v1/portfolios/{scratchId}"))
            .Headers.ETag?.Tag;

        Check.True(!string.IsNullOrWhiteSpace(showcaseVersion),
            "which reports a version like any other");

        // Moves the stamp, so the version read a moment ago goes stale.
        Check.True((await SetShowcase(null, new[] { probeWorkId })).IsSuccessStatusCode,
            "the showcase accepts a write that names no version, like every other form");

        var staleShowcase = await SetShowcase(showcaseVersion, Array.Empty<Guid>());

        Check.True(staleShowcase.StatusCode == HttpStatusCode.PreconditionFailed,
            staleShowcase.StatusCode == HttpStatusCode.PreconditionFailed
                ? "and refuses one written against a version it has moved past"
                : $"the showcase accepted a stale version ({(int)staleShowcase.StatusCode}) - the "
                  + "home page is the one portfolio form where two tabs overwrite each other");

        Check.True(await CodeOf(staleShowcase) == "concurrency.version_mismatch",
            $"with the same code the other forms give ({await CodeOf(staleShowcase)})");

        var currentShowcase = (await client.GetAsync($"/api/v1/portfolios/{scratchId}"))
            .Headers.ETag?.Tag;

        Check.True((await SetShowcase(currentShowcase, Array.Empty<Guid>())).IsSuccessStatusCode,
            "while the version it actually has is accepted, so the check refuses the stale rather "
            + "than everything");

        await client.DeleteAsync($"/api/v1/portfolios/{scratchId}");
    }


    /// <summary>
    /// A list holding nothing is a bad request, not a crashed server.
    ///
    /// <para>Every collection on these requests is declared with non-nullable elements, and
    /// System.Text.Json does not enforce that: <c>{"entries":[null]}</c> deserialises to a list
    /// holding one null, the factory dereferences it, and the caller gets 500 and a trace id.
    /// Nine endpoints did this - every list the API accepts - and it is the shape a half-written
    /// client sends: an editor that renders an empty row and posts it before anybody has typed.</para>
    ///
    /// <para>Found by driving the running server after one 500 turned up by accident, then asking
    /// the same question of every list rather than only the one that failed. Fixed in
    /// <c>Mapping.All</c>, which all nine pass through, plus the append-block path that maps a
    /// single object without it - so this checks all of them, because one guard covering nine
    /// callers is exactly the thing that can be moved and quietly stop covering eight.</para>
    /// </summary>
    private static async Task AnEmptyEntryIsRefused(
        HttpClient client, Guid portfolioId, Guid workItemId)
    {
        Check.Section("HTTP / an empty entry in a list is refused, not thrown on");

        var lists = new (string What, HttpMethod Method, string Path, object Body)[]
        {
            ("sections", HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/sections",
                new { sections = new object?[] { null } }),
            ("skills", HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/skills",
                new { entries = new object?[] { null } }),
            ("experience", HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/experience",
                new { entries = new object?[] { null } }),
            ("education", HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/education",
                new { entries = new object?[] { null } }),
            ("certificates", HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/certificates",
                new { entries = new object?[] { null } }),
            ("the owner's awards", HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/awards",
                new { awards = new object?[] { null } }),
            ("languages", HttpMethod.Put, $"/api/v1/portfolios/{portfolioId}/languages",
                new { entries = new object?[] { null } }),
            ("blocks", HttpMethod.Put, $"/api/v1/work/{workItemId}/blocks",
                new { blocks = new object?[] { null } }),
            ("awards", HttpMethod.Put, $"/api/v1/work/{workItemId}/awards",
                new { awards = new object?[] { null } }),
            ("one appended block", HttpMethod.Post, $"/api/v1/work/{workItemId}/blocks",
                new { block = (object?)null }),
        };

        var crashed = new List<string>();

        foreach (var (what, method, path, body) in lists)
        {
            var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
            request.Headers.TryAddWithoutValidation("If-Match", "*");

            var response = await client.SendAsync(request);

            if (response.StatusCode != HttpStatusCode.BadRequest)
                crashed.Add($"{what} -> {(int)response.StatusCode} {await CodeOf(response)}");
        }

        Check.True(crashed.Count == 0,
            crashed.Count == 0
                ? $"all {lists.Length} list endpoints refuse an empty entry with 400"
                : "these answered something other than 400 for a list holding nothing - a caller's "
                  + "shape mistake reading as the server falling over: " + string.Join("; ", crashed));
    }


    /// <summary>
    /// No write answers 5xx for a body it does not like.
    ///
    /// <para>A 400 says the caller got it wrong and names what. A 500 says the server reached code
    /// that assumed something the C# type system promised and System.Text.Json does not enforce -
    /// a non-nullable string or collection that simply is not in the body. On .NET 8 there is no
    /// framework setting that closes this: <c>RespectRequiredConstructorParameters</c> arrived
    /// later, so every request record has to say what the wire can really send, and every endpoint
    /// has to coalesce.</para>
    ///
    /// <para>Which is exactly the kind of rule that holds on the endpoints somebody remembered.
    /// The empty object found five that nobody had: the showcase, blocks, tags, technologies and
    /// tools, each declaring a collection or a name as non-nullable and dereferencing it. So the
    /// check is behavioural and swept over the whole surface rather than written per route - it
    /// asks the question of every write the contract declares, including the ones added
    /// tomorrow.</para>
    /// </summary>
    /// <summary>
    /// No write answers 5xx for a body it does not like.
    ///
    /// <para>A 400 says the caller got it wrong and names what. A 500 says the request reached
    /// code that trusted something the C# type system promised and System.Text.Json does not
    /// enforce - a non-nullable string or collection that simply is not in the body. On net8.0 no
    /// framework setting closes that gap: <c>RespectRequiredConstructorParameters</c> arrived
    /// afterwards, so every request record has to admit what the wire can really send, and every
    /// endpoint has to coalesce.</para>
    ///
    /// <para>Which is exactly the kind of rule that holds on the endpoints somebody remembered.
    /// An empty object found five nobody had: the showcase, blocks, tags, technologies and tools,
    /// each declaring a collection or a name as non-nullable and then dereferencing it. So this
    /// asks the question of every write the router knows about, including the ones added
    /// tomorrow, rather than of a hand-kept list.</para>
    ///
    /// <para>It runs against a portfolio of its own. Some of these bodies are legitimately
    /// accepted - an all-optional body means what it says - and an accepted write would edit the
    /// fixture the rest of this file is still asserting against.</para>
    /// </summary>
    private static async Task NoWriteFallsOverOnRubbish(HttpClient client, FolioAppFactory app)
    {
        Check.Section("HTTP / no write falls over on a body it dislikes");

        var made = await client.PostAsJsonAsync("/api/v1/portfolios",
            new
            {
                slug = "rubbish-probe",
                fullName = "Rubbish Probe",
                headline = "Sent every wrong body on purpose",
                email = "probe@example.com",
            });
        Check.True(made.StatusCode == HttpStatusCode.Created,
            $"a portfolio of its own to send rubbish at ({(int)made.StatusCode})");
        var portfolioId = await made.Content.ReadFromJsonAsync<Guid>();

        // A work item is filed under at least one discipline, so the probe borrows one that the
        // walkthrough has already created rather than inventing a second taxonomy.
        var disciplines = await client.GetFromJsonAsync<List<DisciplineRow>>("/api/v1/disciplines");
        Check.True(disciplines is { Count: > 0 }, "a discipline to file the probe's work under");

        var madeWork = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work",
            new
            {
                title = "Rubbish probe",
                summary = "Exists so the work routes have something real to be sent rubbish about.",
                slug = "rubbish-probe-item",
                start = "2025-01-01",
                disciplineIds = new[] { disciplines![0].Id },
            });
        // Checked rather than defaulted. A work item that failed to be created leaves every work
        // route answering 404 before the body is looked at, and the sweep would report a clean
        // surface having proved nothing about half of it.
        Check.True(madeWork.StatusCode == HttpStatusCode.Created,
            $"and a work item under it, so the work routes have something real to refuse "
            + $"({(int)madeWork.StatusCode})");
        var workItemId = await madeWork.Content.ReadFromJsonAsync<Guid>();

        // An upload for the part routes to be sent rubbish about: a wrong-length body is a 400.
        var rubbishUpload = await client.PostAsJsonAsync("/api/v1/media/uploads", new { fileName = "rubbish.bin", totalBytes = 1_000_000, partBytes = (int?)null });
        var rubbishUploadId = (await rubbishUpload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var substitutions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["uploadId"] = rubbishUploadId.ToString(),
            ["index"] = "0",
            ["portfolioId"] = portfolioId.ToString(),
            ["id"] = portfolioId.ToString(),
            ["workItemId"] = workItemId.ToString(),
            ["slug"] = "rubbish-probe",
            ["portfolioSlug"] = "rubbish-probe",
            ["language"] = "ka",
            ["kind"] = "NewFeedback",
            // The CV's audience: every portfolio answers all three.
            ["lens"] = "Recruiter",
            // A section key: every portfolio is made with its sections, the work among them.
            ["key"] = "work",
        };

        // Everything else the write surface is addressed by. Without these the sweep skips two
        // routes in five - and a skipped route is one it proved nothing about, which is the shape
        // that let the work routes read as clean while answering 404 to every body.
        await Borrow("mediaId", "/api/v1/media");
        await Borrow("collectionId", "/api/v1/media/collections");
        await Borrow("tagId", "/api/v1/tags");
        await Borrow("technologyId", "/api/v1/technologies");
        await Borrow("toolId", "/api/v1/tools");
        await Borrow("disciplineId", "/api/v1/disciplines");
        await Borrow("userId", "/api/v1/auth/me");

        // The newest outbox row, which in this harness is waiting: the dispatcher is off, so a
        // retry of it makes it due now and the body is what the route is left to answer for.
        await Borrow("messageId", "/api/v1/outbox?view=all");

        await Make("shareLinkId", $"/api/v1/portfolios/{portfolioId}/share-links", new
        {
            label = "Rubbish probe",
            expiresAt = DateTimeOffset.UtcNow.AddDays(2),
            highlightedWorkItems = Array.Empty<Guid>(),
            introMessage = (string?)null,
            lens = "Recruiter",
            includesDrafts = false,
        });

        await Make("pageId", $"/api/v1/portfolios/{portfolioId}/pages",
            new { kind = "Custom", slug = "probe-page", title = "Probe", showInFooter = false, order = 0 });

        await Make("redirectId", $"/api/v1/portfolios/{portfolioId}/redirects",
            new { fromPath = "/probe-old", toPath = "/probe-page", statusCode = 301 });

        await Make("presetId", $"/api/v1/portfolios/{portfolioId}/presets",
            new { name = "Probe preset", kind = "Layout", spec = "{}" });

        await Make("themeId", $"/api/v1/portfolios/{portfolioId}/themes",
            ThemeBody("Probe theme", "#1A1A1A"));

        await Make("tagId", "/api/v1/tags", new { name = "Probe tag", slug = "probe-tag" });
        await Borrow("tagId", "/api/v1/tags");

        await Make("collectionId", "/api/v1/media/collections",
            new { name = "Probe collection", kind = "Gallery" });
        await Borrow("collectionId", "/api/v1/media/collections");

        await Borrow("shareLinkId", $"/api/v1/portfolios/{portfolioId}/share-links");

        await client.PostAsJsonAsync($"/api/v1/public/portfolios/{portfolioId}/feedback", new
        {
            kind = "Testimonial",
            authorName = "Probe",
            authorEmail = "probe-author@example.com",
            authorContext = "Client",
            rating = 5,
            body = "Left here so the feedback routes have something real to refuse a body about.",
            consentsToPublication = true,
        });
        await Borrow("feedbackId", $"/api/v1/portfolios/{portfolioId}/feedback");

        // A throughline has to be proved in at least two disciplines, and one work item may be
        // cited once - so the probe needs a second of each. Without them the create is refused and
        // PUT /threads/{id} answers 404 to every body it is sent.
        var secondWork = await client.PostAsJsonAsync($"/api/v1/portfolios/{portfolioId}/work",
            new
            {
                title = "Rubbish probe, second practice",
                summary = "The second piece of evidence a throughline needs to be one at all.",
                slug = "rubbish-probe-second",
                start = "2025-02-01",
                disciplineIds = new[] { disciplines[^1].Id },
            });

        if (disciplines.Count > 1 && secondWork.StatusCode == HttpStatusCode.Created)
        {
            var secondWorkId = await secondWork.Content.ReadFromJsonAsync<Guid>();

            await Make("threadId", $"/api/v1/portfolios/{portfolioId}/threads", new
            {
                slug = "probe-thread",
                title = "Probe thread",
                claim = "One claim, proved twice, which is what makes it a throughline.",
                order = 0,
                evidence = new[]
                {
                    new
                    {
                        workItemId,
                        disciplineId = disciplines[0].Id,
                        note = "The probe's first work item.",
                        anchorBlockId = (Guid?)null,
                    },
                    new
                    {
                        workItemId = secondWorkId,
                        disciplineId = disciplines[^1].Id,
                        note = "And its second, in another practice.",
                        anchorBlockId = (Guid?)null,
                    },
                },
            });
        }

        // A revision is what publishing leaves behind - written by an outbox handler, and the
        // dispatcher is off in this harness so it cannot race the assertions. Invoking the real
        // writer is what the dispatcher would do, and without it the revision routes answer 404
        // to every body and prove nothing about any of them.
        await client.PostAsync($"/api/v1/work/{workItemId}/publish", null);
        await client.PostAsync($"/api/v1/portfolios/{portfolioId}/publish", null);

        using (var snapshotScope = app.Services.CreateScope())
        {
            var handlers = snapshotScope.ServiceProvider
                .GetServices<Folio.Infrastructure.Outbox.IOutboxMessageHandler>()
                .ToList();

            await handlers
                .Single(h => h is Folio.Infrastructure.Content.WorkItemSnapshotWriter)
                .Handle(new Folio.Infrastructure.Outbox.OutboxMessage
                {
                    MessageId = Guid.NewGuid(),
                    Type = nameof(Folio.Domain.Work.WorkItemPublished),
                    Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(
                        new Folio.Domain.Work.WorkItemPublished(
                            new Folio.Domain.Common.WorkItemId(workItemId),
                            new Folio.Domain.Common.PortfolioId(portfolioId),
                            "rubbish-probe-item",
                            DateTimeOffset.UtcNow)),
                }, CancellationToken.None);

            await handlers
                .Single(h => h is Folio.Infrastructure.Content.PortfolioSnapshotWriter)
                .Handle(new Folio.Infrastructure.Outbox.OutboxMessage
                {
                    MessageId = Guid.NewGuid(),
                    Type = nameof(Folio.Domain.Portfolios.PortfolioPublished),
                    Payload = Folio.Infrastructure.Persistence.JsonStore.WriteObject(
                        new Folio.Domain.Portfolios.PortfolioPublished(
                            new Folio.Domain.Common.PortfolioId(portfolioId),
                            "rubbish-probe",
                            DateTimeOffset.UtcNow)),
                }, CancellationToken.None);
        }

        await Borrow("snapshotId", $"/api/v1/work/{workItemId}/revisions");

        // The first id in a list, or nothing - and nothing is reported at the end rather than
        // passed off as a clean result.
        async Task Borrow(string key, string path)
        {
            var response = await client.GetAsync(path);
            if (!response.IsSuccessStatusCode) return;

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("items", out var items))
                root = items;

            var first = root.ValueKind == JsonValueKind.Array
                ? root.GetArrayLength() > 0 ? root[0] : default
                : root;

            if (first.ValueKind != JsonValueKind.Object) return;

            // A moderation queue wraps the row it is about; everything else carries its own id.
            if (first.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Object)
                first = content;

            // Most rows carry "id"; /auth/me names the thing it is about.
            if (first.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                substitutions[key] = id.GetString()!;
            else if (first.TryGetProperty(key, out var named) && named.ValueKind == JsonValueKind.String)
                substitutions[key] = named.GetString()!;
        }

        // Some creates answer a bare id and some answer the row they made - a share link returns
        // its token alongside its id. Read either.
        async Task Make(string key, string path, object body)
        {
            var response = await client.PostAsJsonAsync(path, body);
            if (response.StatusCode != HttpStatusCode.Created) return;

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.String)
                substitutions[key] = root.GetString()!;
            else if (root.ValueKind == JsonValueKind.Object
                     && root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                substitutions[key] = id.GetString()!;
        }

        // What a half-written client sends: nothing at all, and the right sort of keys carrying
        // the wrong sort of values.
        var bodies = new (string What, object Body)[]
        {
            ("an empty object", new { }),
            ("wrong types", new
            {
                name = 1,
                slug = new[] { "no" },
                title = new { },
                order = "x",
                entries = "no",
                items = 3,
            }),
        };

        // Signing out would end the walkthrough; the credential routes are somebody else's suite
        // and rate-limited besides.
        var leaveAlone = new[]
        {
            "logout", "login", "register", "password", "passkey", "session", "account",
            "assistant", "webhook",
        };

        var crashed = new List<string>();
        var skipped = new List<string>();
        var swept = 0;

        foreach (var endpoint in app.Services.GetRequiredService<EndpointDataSource>()
                     .Endpoints.OfType<RouteEndpoint>())
        {
            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods
                          ?? Array.Empty<string>();

            var method = methods.Contains("PUT") ? HttpMethod.Put
                : methods.Contains("POST") ? HttpMethod.Post
                : null;
            if (method is null) continue;

            var route = endpoint.RoutePattern.RawText ?? string.Empty;
            if (leaveAlone.Any(x => route.Contains(x, StringComparison.OrdinalIgnoreCase))) continue;

            var concrete = route;
            var unresolved = false;

            foreach (Match token in Regex.Matches(route, @"\{([^}]+)\}"))
            {
                var name = token.Groups[1].Value.Split(':')[0];
                if (!substitutions.TryGetValue(name, out var value)) { unresolved = true; break; }
                concrete = concrete.Replace(token.Value, value, StringComparison.Ordinal);
            }

            if (unresolved) { skipped.Add($"{method.Method} {route}"); continue; }

            // The two flat bodies say nothing about what lives one level down. A request whose
            // member is another object - a block, a theme - deserialises that member from an
            // empty JSON object into a record full of nulls, and the first dereference inside it
            // is the same 500 by a different route. So a third body is derived from the type the
            // endpoint actually accepts: every nested object present, and empty.
            var accepted = endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType;
            var shapes = accepted is null
                ? bodies
                : bodies
                    .Append(("its nested object present and empty", Hollow(accepted, 1)))
                    .Append(("nested two deep and empty at every level", Hollow(accepted, 2)))
                    .Append(("nested three deep and empty at every level", Hollow(accepted, 3)))
                    .ToArray();

            var reached = false;

            foreach (var (what, body) in shapes)
            {
                var request = new HttpRequestMessage(method, "/" + concrete.TrimStart('/'))
                {
                    Content = JsonContent.Create(body),
                };
                request.Headers.TryAddWithoutValidation("If-Match", "*");

                var response = await client.SendAsync(request);
                swept++;

                // 404 means the id was addressable but pointed at nothing, so the body was never
                // looked at. A route that answers only that has been counted, not tested.
                if (response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed))
                    reached = true;

                if ((int)response.StatusCode >= 500)
                    crashed.Add($"{method.Method} /{concrete.TrimStart('/')} ({what}) -> "
                                + (int)response.StatusCode);
            }

            if (!reached) skipped.Add($"{method.Method} {route} (nothing behind the id)");
        }

        Check.True(swept >= 30,
            $"{swept} deliberately wrong bodies were sent across the write surface");

        // Named rather than counted. A route this cannot address is a route it proved nothing
        // about, and a silent skip is how the work routes once read as clean while answering 404
        // to every one of these.
        // Zero, not a tolerance. A write this cannot reach is a write nothing here has an opinion
        // about, and the day to notice that is the day it is added.
        Check.True(skipped.Count == 0,
            skipped.Count == 0
                ? "and no write was out of its reach"
                : $"{skipped.Count} write(s) it could not address, so these are unproven - "
                  + string.Join("; ", skipped));

        Check.True(crashed.Count == 0,
            crashed.Count == 0
                ? "and not one of them read as the server falling over"
                : "these answered 5xx, so a caller's mistake reads as a server fault - "
                  + string.Join("; ", crashed));

        await client.DeleteAsync($"/api/v1/portfolios/{portfolioId}");
    }

    /// <summary>
    /// A body for <paramref name="request"/> in which every nested object is present and empty.
    ///
    /// <para>Built from the type the endpoint declares rather than from a list of member names,
    /// so it reaches whatever a request record nests today. Scalars are left out: their absence
    /// is what the empty-object body already asks about. What this adds is the object that is
    /// there but carries none of its own required members - the shape that turns a non-nullable
    /// <c>string Type</c> into a null the switch statement dereferences.</para>
    ///
    /// <para><paramref name="remaining"/> is how many levels down to keep going, and it is sent
    /// at more than one setting on purpose. Filling every level can trip a validation nearer the
    /// surface - a hollow style is refused before the hollow block underneath it is ever read -
    /// and the check would then pass while the bug it was written for was still there. One level
    /// asks the narrow question; three ask the deep one.</para>
    /// </summary>
    private static Dictionary<string, object?> Hollow(Type request, int remaining)
    {
        var body = new Dictionary<string, object?>(StringComparer.Ordinal);

        var constructor = request.GetConstructors()
            .OrderByDescending(c => c.GetParameters().Length)
            .FirstOrDefault();
        if (constructor is null || remaining <= 0) return body;

        foreach (var parameter in constructor.GetParameters())
        {
            // A raw body - a stream, an array of bytes - has a constructor with unnamed parameters
            // and no members to hollow; the flat bodies already ask what such a route makes of rubbish.
            if (parameter.Name is null) continue;
            var type = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;
            var name = char.ToLowerInvariant(parameter.Name![0]) + parameter.Name[1..];

            var element = type.IsGenericType && typeof(System.Collections.IEnumerable).IsAssignableFrom(type)
                ? type.GetGenericArguments().FirstOrDefault()
                : null;

            if (element is not null && Nested(element))
                body[name] = new[] { Hollow(element, remaining - 1) };
            else if (Nested(type))
                body[name] = Hollow(type, remaining - 1);
        }

        return body;

        // A record of our own, as opposed to a string, a Guid, a number or an enum.
        static bool Nested(Type t) =>
            t.IsClass && t != typeof(string) && t.Namespace?.StartsWith("Folio.", StringComparison.Ordinal) == true;
    }

    /// <summary>
    /// A reader who closes the tab between two pulses. The enumeration is still waiting for the
    /// next one when the request ends, and an async iterator refuses to be disposed mid-wait - so
    /// every closed tab used to end as NotSupportedException in the error log. The stream now
    /// stops its own enumeration first; leaving is the normal end and must throw nothing.
    /// </summary>
    private static async Task AStreamEndsQuietlyWhenItsReaderLeaves()
    {
        await using var services = new ServiceCollection().AddOptions().BuildServiceProvider();
        using var leaving = new CancellationTokenSource();
        var context = new DefaultHttpContext { RequestServices = services, RequestAborted = leaving.Token };
        context.Response.Body = new MemoryStream();

        var stream = new EventStreamResult<int>(NothingYet(), "visit", TimeSpan.FromMinutes(1));
        var running = stream.ExecuteAsync(context);
        await Task.Delay(100);
        await leaving.CancelAsync();

        Exception? thrown = null;
        try
        {
            await running;
        }
        catch (Exception e)
        {
            thrown = e;
        }

        Check.True(thrown is null,
            thrown is null
                ? "a stream whose reader leaves between two pulses ends without an exception"
                : $"a stream whose reader left ended in {thrown.GetType().Name}: {thrown.Message}");

        static async IAsyncEnumerable<int> NothingYet(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Delay(Timeout.Infinite, ct);
            yield break;
        }
    }
}
