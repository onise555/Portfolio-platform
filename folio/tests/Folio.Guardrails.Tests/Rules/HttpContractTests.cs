using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Folio.TestKit;

namespace Folio.Guardrails;

/// <summary>
/// Real HTTP through the real pipeline: routing, model binding, authorization, the Result to
/// ProblemDetails mapping, caching headers, and the OpenAPI document. Everything below this
/// line has been exercised end to end rather than reasoned about.
/// </summary>
public static class HttpContractTests
{
    private const string ActorHeader = "X-Folio-Actor";

    public static async Task Run(FolioAppFactory app)
    {
        var client = app.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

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

        Check.Section("HTTP / bootstrap and the closed door behind it");

        var first = await client.PostAsJsonAsync("/api/users",
            new { email = "owner@example.com", displayName = "Owner", role = "Owner", password = "correct-horse-battery" });
        Check.True(first.StatusCode == HttpStatusCode.Created,
            $"the first account bootstraps without credentials ({(int)first.StatusCode})");

        var ownerId = await first.Content.ReadFromJsonAsync<Guid>();

        var second = await client.PostAsJsonAsync("/api/users",
            new { email = "intruder@example.com", displayName = "Intruder", role = "Owner", password = "correct-horse-battery" });
        Check.True(second.StatusCode == HttpStatusCode.Unauthorized,
            $"registration closes once an account exists ({(int)second.StatusCode})");
        Check.True(await CodeOf(second) == "auth.required", "and says exactly why: auth.required");

        var escalation = await client.PutAsJsonAsync($"/api/users/{ownerId}",
            new { displayName = "Hijacked", role = "Owner" });
        Check.True(escalation.StatusCode == HttpStatusCode.Unauthorized,
            $"an anonymous caller cannot grant themselves ownership ({(int)escalation.StatusCode})");

        var enumerate = await client.GetAsync("/api/users");
        Check.True(enumerate.StatusCode == HttpStatusCode.Unauthorized,
            "an anonymous caller cannot enumerate accounts and their email addresses");

        Check.Section("HTTP / signing in for real");

        var badLogin = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "owner@example.com", password = "not-the-password" });
        Check.True(badLogin.StatusCode == HttpStatusCode.BadRequest,
            $"a wrong password is refused ({(int)badLogin.StatusCode})");
        Check.True(await CodeOf(badLogin) == "auth.invalid_credentials",
            "with a code that reveals nothing about which part was wrong");

        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "owner@example.com", password = "correct-horse-battery" });
        Check.True(login.IsSuccessStatusCode, $"the owner signs in ({(int)login.StatusCode})");
        Check.True(login.Headers.TryGetValues("Set-Cookie", out var cookies)
                   && cookies.Any(c => c.Contains("folio.auth") && c.Contains("httponly", StringComparison.OrdinalIgnoreCase)),
            "and receives an http-only session cookie");

        var anonymous = await client.GetAsync("/api/auth/me");
        Check.True(anonymous.StatusCode is HttpStatusCode.OK or HttpStatusCode.Unauthorized,
            "the identity endpoint answers without redirecting to a login page");

        Check.Section("HTTP / the owner's happy path");

        client.DefaultRequestHeaders.Remove(ActorHeader);
        client.DefaultRequestHeaders.Add(ActorHeader, ownerId.ToString());

        var created = await client.PostAsJsonAsync("/api/portfolios",
            new { slug = "system-probe", fullName = "Onise", headline = "Fullstack Developer", email = "owner@example.com" });
        Check.True(created.StatusCode == HttpStatusCode.Created, $"portfolio created ({(int)created.StatusCode})");
        var portfolioId = await created.Content.ReadFromJsonAsync<Guid>();

        var draft = await client.GetAsync("/api/public/portfolios/system-probe");
        Check.True(draft.StatusCode == HttpStatusCode.NotFound, "a draft is invisible to visitors");

        var published = await client.PostAsync($"/api/portfolios/{portfolioId}/publish", null);
        Check.True(published.StatusCode == HttpStatusCode.NoContent, $"published ({(int)published.StatusCode})");

        var live = await client.GetAsync("/api/public/portfolios/system-probe");
        Check.True(live.IsSuccessStatusCode, "the published portfolio is public");

        Check.Section("HTTP / caching, errors and machine-readable output");

        var etag = live.Headers.ETag?.Tag;
        Check.True(!string.IsNullOrEmpty(etag), "the response carries an ETag");

        var conditional = new HttpRequestMessage(HttpMethod.Get, "/api/public/portfolios/system-probe");
        conditional.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(etag!));
        var notModified = await client.SendAsync(conditional);
        Check.True(notModified.StatusCode == HttpStatusCode.NotModified,
            $"an unchanged portfolio answers 304 with no body ({(int)notModified.StatusCode})");

        var missing = await client.GetAsync("/api/public/portfolios/no-such-portfolio");
        Check.True(missing.StatusCode == HttpStatusCode.NotFound, "an unknown slug answers 404");
        Check.True(await CodeOf(missing) == "portfolio.not_found",
            "and carries the stable code a client can branch on");

        var invalid = await client.PostAsJsonAsync("/api/portfolios",
            new { slug = "x", fullName = "Too Short Slug", headline = "Dev", email = "owner@example.com" });
        Check.True(invalid.StatusCode == HttpStatusCode.BadRequest,
            $"a domain invariant surfaces as 400 ({(int)invalid.StatusCode})");
        Check.True(await CodeOf(invalid) == "slug.too_short", "with the exact invariant that failed");

        var robots = await client.GetAsync("/robots.txt");
        var robotsBody = await robots.Content.ReadAsStringAsync();
        Check.True(robots.IsSuccessStatusCode && robotsBody.Contains("ClaudeBot") && robotsBody.Contains("Disallow: /s/"),
            "robots.txt admits research agents and hides targeted share links");

        var llms = await client.GetAsync("/api/public/portfolios/system-probe/llms.txt");
        var llmsBody = await llms.Content.ReadAsStringAsync();
        Check.True(llms.IsSuccessStatusCode && llmsBody.Contains("# Onise"),
            "llms.txt renders a quotable digest for an agent");

        var sitemap = await client.GetAsync("/api/public/portfolios/system-probe/sitemap.xml");
        var sitemapBody = await sitemap.Content.ReadAsStringAsync();
        Check.True(sitemap.IsSuccessStatusCode && sitemapBody.Contains("<urlset"),
            "sitemap.xml renders valid XML");

        var cv = await client.GetAsync("/api/public/portfolios/system-probe/cv?lens=Recruiter");
        Check.True(cv.IsSuccessStatusCode, "the recruiter CV renders");
        Check.True((await client.GetAsync("/api/public/portfolios/system-probe/cv?lens=Astronaut")).StatusCode
                   == HttpStatusCode.BadRequest, "an unknown lens is refused, not silently defaulted");

        var share = await client.GetAsync("/s/this-token-does-not-exist-and-is-long-enough");
        Check.True(share.StatusCode == HttpStatusCode.NotFound, "an unknown share token answers 404");
    }

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(body)) return null;

        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
