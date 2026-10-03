using System.Net;
using System.Text;
using Folio.Infrastructure.Security;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The Cloudflare verifier, against a handler that plays Cloudflare.
///
/// <para>Four answers matter: off without a secret and passing everything; refusing a missing
/// token without a round trip; believing siteverify's yes and its no; and standing open when
/// Cloudflare cannot be reached, because a form a third party's outage can close is the outage
/// SPEC 9 says this site does not have.</para>
/// </summary>
public static class TurnstileTests
{
    public static async Task Run()
    {
        Check.Section("Turnstile / off without a secret, honest with one");

        var unconfigured = Verifier(new TurnstileOptions(), new Scripted(_ => throw new InvalidOperationException("not called")));
        Check.True(!unconfigured.IsEnabled, "with no secret the verifier reports itself off");
        Check.True(await unconfigured.Verify(null, default),
            "and passes a submission with no token without asking anybody");

        var cloudflare = new Scripted(request =>
        {
            var body = request.Content!.ReadAsStringAsync().Result;
            var ok = body.Contains("response=good", StringComparison.Ordinal);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    ok ? "{\"success\":true}" : "{\"success\":false,\"error-codes\":[\"invalid-input-response\"]}",
                    Encoding.UTF8, "application/json"),
            };
        });

        var configured = Verifier(new TurnstileOptions { SecretKey = "0x-secret" }, cloudflare);
        Check.True(configured.IsEnabled, "with a secret the verifier is on");

        Check.True(!await configured.Verify(" ", default),
            "a blank token is refused without a round trip");
        Check.True(cloudflare.Calls == 0, "really without one");

        Check.True(await configured.Verify("good", default), "a token siteverify accepts passes");
        Check.True(!await configured.Verify("bad", default), "and one it rejects does not");
        Check.True(cloudflare.Calls == 2, "each of those was one call");

        Check.True(cloudflare.LastBody!.Contains("secret=0x-secret", StringComparison.Ordinal)
                   && !cloudflare.LastBody.Contains("remoteip", StringComparison.Ordinal),
            "sending the secret the way siteverify wants it, and not the visitor's address");

        Check.Section("Turnstile / Cloudflare down leaves the door on the other two guards");

        var down = Verifier(new TurnstileOptions { SecretKey = "0x-secret" },
            new Scripted(_ => throw new HttpRequestException("connection refused")));
        Check.True(await down.Verify("anything", default),
            "a verifier that cannot reach Cloudflare passes the submission rather than closing the form");

        var broken = Verifier(new TurnstileOptions { SecretKey = "0x-secret" },
            new Scripted(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)));
        Check.True(await broken.Verify("anything", default),
            "and so does one that gets a 5xx back");
    }

    private static TurnstileVerifier Verifier(TurnstileOptions options, HttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(options), NullLogger<TurnstileVerifier>.Instance);

    private sealed class Scripted : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;

        public Scripted(Func<HttpRequestMessage, HttpResponseMessage> answer) => _answer = answer;

        public int Calls { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return _answer(request);
        }
    }
}
