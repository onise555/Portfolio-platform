using System.Net;

namespace Folio.Guardrails;

/// <summary>
/// A browser, reduced to the two things one does that this API depends on: it keeps cookies
/// between calls, and it echoes the readable <c>XSRF-TOKEN</c> cookie back in the
/// <c>X-XSRF-TOKEN</c> header on every write.
///
/// <para>Both here rather than in each test, because neither is a test concern - they are what
/// any real client has to do, and Angular's own HttpClient does the second automatically for
/// exactly these two names. A suite that skipped it would be exercising an API no browser can
/// talk to, which is how the development actor header ended up being the only path under test.</para>
///
/// <para>Cookies are handled in this handler rather than by the factory's own container: adding
/// a custom handler replaces that container, so a client that wants both has to carry both.</para>
/// </summary>
public sealed class DoubleSubmitHandler : DelegatingHandler
{
    private readonly CookieContainer _cookies = new();

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;

        var jar = _cookies.GetCookieHeader(uri);
        if (jar.Length > 0) request.Headers.TryAddWithoutValidation("Cookie", jar);

        var safe = request.Method == HttpMethod.Get
                   || request.Method == HttpMethod.Head
                   || request.Method == HttpMethod.Options;

        // Only when the header is not already set, so a test that deliberately omits or corrupts
        // the token still can - otherwise the refusal path would be untestable.
        if (!safe && !request.Headers.Contains("X-XSRF-TOKEN")
            && _cookies.GetCookies(uri)["XSRF-TOKEN"]?.Value is { Length: > 0 } token)
            request.Headers.TryAddWithoutValidation("X-XSRF-TOKEN", Uri.UnescapeDataString(token));

        var response = await base.SendAsync(request, ct);

        if (response.Headers.TryGetValues("Set-Cookie", out var set))
            foreach (var cookie in set)
                try { _cookies.SetCookies(uri, cookie); }
                catch (CookieException) { /* a malformed cookie is the server's problem to fail on */ }

        return response;
    }
}
