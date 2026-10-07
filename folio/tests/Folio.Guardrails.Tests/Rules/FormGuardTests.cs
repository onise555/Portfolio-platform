using System.Net;
using System.Net.Http.Json;
using Folio.Application.Abstractions;
using Folio.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Guardrails;

/// <summary>
/// SPEC 7.3's three guards on the forms a stranger can post to, each driven over HTTP.
///
/// <para>On a harness of its own, with the challenge replaced by a verifier that says yes to one
/// token and no to everything else - Cloudflare cannot be asked from a test, and what is under
/// test is the door, not the lock. The portfolio does not exist, and that is deliberate: a guard
/// that refuses answers 400 with its own code before any handler runs, and a guard that lets a
/// submission through answers 404 from the handler. The two are told apart by the code.</para>
/// </summary>
public static class FormGuardTests
{
    private const string Feedback = "/api/v1/public/portfolios/00000000-0000-0000-0000-000000000001/feedback";
    private const string Cv = "/api/v1/public/portfolios/nobody/cv/request";

    public static async Task Run()
    {
        Check.Section("Forms / a honeypot, a stopwatch and a challenge at every public door");

        await using var app = new FolioAppFactory(
            new Dictionary<string, string>
            {
                ["RateLimits:Feedback:PermitLimit"] = "50",
                ["RateLimits:CvRequest:PermitLimit"] = "50",
            },
            services => services.AddSingleton<ITurnstileVerifier>(new OneTokenVerifier("let-me-in")));

        var visitor = app.CreateClient();
        var opened = DateTimeOffset.UtcNow.AddSeconds(-30);

        // ---- the honeypot ----

        var honey = await visitor.PostAsJsonAsync(Feedback, new
        {
            kind = "Testimonial",
            authorName = "Bot",
            body = "Great service, visit my site for more.",
            website = "https://example.invalid",
            formOpenedAt = opened,
            turnstileToken = "let-me-in",
        });
        var honeyCode = await CodeOf(honey);
        Check.True(honey.StatusCode == HttpStatusCode.BadRequest && honeyCode == "form.bot_suspected",
            $"a testimonial with the hidden field filled in is refused as a bot ({(int)honey.StatusCode}, {honeyCode})");

        // ---- the stopwatch ----

        var instant = await visitor.PostAsJsonAsync(Feedback, new
        {
            kind = "PrivateNote",
            authorName = "Bot",
            body = "A note sent the instant the form opened.",
            formOpenedAt = DateTimeOffset.UtcNow,
            turnstileToken = "let-me-in",
        });
        var instantCode = await CodeOf(instant);
        Check.True(instant.StatusCode == HttpStatusCode.BadRequest && instantCode == "form.bot_suspected",
            $"a contact note sent under two seconds after the form opened is refused ({(int)instant.StatusCode})");

        var cvInstant = await visitor.PostAsJsonAsync(Cv, new
        {
            email = "fast@example.com",
            name = "Bot",
            context = "Now.",
            formOpenedAt = DateTimeOffset.UtcNow.AddMilliseconds(-500),
            turnstileToken = "let-me-in",
        });
        var cvInstantCode = await CodeOf(cvInstant);
        Check.True(cvInstant.StatusCode == HttpStatusCode.BadRequest && cvInstantCode == "form.bot_suspected",
            $"and so is a CV request ({(int)cvInstant.StatusCode})");

        // A visitor whose clock runs ahead of the server's: the form "opened" in the future. That
        // is a fast laptop, not a fast script, and it reaches the handler.
        var fastClock = await visitor.PostAsJsonAsync(Cv, new
        {
            email = "ahead@example.com",
            name = "Nino",
            context = "For a role.",
            formOpenedAt = DateTimeOffset.UtcNow.AddMinutes(3),
            turnstileToken = "let-me-in",
        });
        Check.True(fastClock.StatusCode == HttpStatusCode.NotFound,
            $"a form opened by a clock running ahead is not read as a bot ({(int)fastClock.StatusCode})");

        // ---- the challenge ----

        var noToken = await visitor.PostAsJsonAsync(Feedback, new
        {
            kind = "Question",
            authorName = "Nino",
            body = "Is the subtitle pipeline open to contributions?",
            formOpenedAt = opened,
        });
        var noTokenCode = await CodeOf(noToken);
        Check.True(noToken.StatusCode == HttpStatusCode.BadRequest && noTokenCode == "form.turnstile_failed",
            $"with the challenge switched on, a submission with no token is refused ({(int)noToken.StatusCode})");

        var wrongToken = await visitor.PostAsJsonAsync(Cv, new
        {
            email = "someone@example.com",
            name = "Nino",
            context = "For a role.",
            formOpenedAt = opened,
            turnstileToken = "forged",
        });
        var wrongTokenCode = await CodeOf(wrongToken);
        Check.True(wrongToken.StatusCode == HttpStatusCode.BadRequest && wrongTokenCode == "form.turnstile_failed",
            $"and one whose token the challenge rejects ({(int)wrongToken.StatusCode})");

        // ---- a person ----

        var person = await visitor.PostAsJsonAsync(Feedback, new
        {
            kind = "PrivateNote",
            authorName = "Nino",
            authorEmail = "nino@example.com",
            body = "Could we talk about the pipeline next week?",
            formOpenedAt = opened,
            turnstileToken = "let-me-in",
        });
        var personCode = await CodeOf(person);
        Check.True(person.StatusCode == HttpStatusCode.NotFound && personCode == "portfolio.not_found",
            $"a note that took thirty seconds, with an empty honeypot and a good token, reaches the handler ({(int)person.StatusCode}, {personCode})");

        var personCv = await visitor.PostAsJsonAsync(Cv, new
        {
            email = "nino@example.com",
            name = "Nino",
            context = "For a role.",
            formOpenedAt = opened,
            turnstileToken = "let-me-in",
        });
        Check.True(personCv.StatusCode == HttpStatusCode.NotFound,
            $"and so does a CV request ({(int)personCv.StatusCode})");

        // A client that predates the fields - no timestamp, no token - is not a bot by that alone.
        // The challenge, when on, still has to be passed.
        var legacy = await visitor.PostAsJsonAsync(Feedback, new
        {
            kind = "Testimonial",
            authorName = "Old client",
            body = "Posted from a form that sends nothing extra.",
            turnstileToken = "let-me-in",
        });
        Check.True(legacy.StatusCode == HttpStatusCode.NotFound,
            $"a submission with no timestamp is judged on the honeypot and the challenge alone ({(int)legacy.StatusCode})");
    }

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            return problem.TryGetProperty("code", out var code) ? code.GetString() : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private sealed class OneTokenVerifier : ITurnstileVerifier
    {
        private readonly string _accepted;
        public OneTokenVerifier(string accepted) => _accepted = accepted;

        public bool IsEnabled => true;

        public string? SiteKey => "test-site-key";

        public Task<bool> Verify(string? token, CancellationToken ct) =>
            Task.FromResult(token == _accepted);
    }
}
