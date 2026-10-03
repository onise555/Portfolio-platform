using System.Net;
using System.Net.Http.Json;

namespace Folio.Guardrails;

/// <summary>
/// The first account on a fresh harness, signed in.
///
/// <para>A rule that boots its own <see cref="FolioAppFactory"/> starts from an empty database,
/// where registration is open until the first account exists. These two calls are what every
/// such rule would otherwise repeat, and the second of them is the one worth not getting subtly
/// wrong: the client has to carry the cookie and echo the XSRF token, or every write after sign-in
/// answers 400 for a reason that has nothing to do with the rule.</para>
/// </summary>
internal static class Owners
{
    public const string Email = "owner@example.com";
    public const string Password = "correct-horse-battery";

    public static async Task<HttpClient> SignedIn(FolioAppFactory app)
    {
        var client = app.CreateDefaultClient(new DoubleSubmitHandler());
        client.BaseAddress = new Uri("http://localhost");

        var registered = await client.PostAsJsonAsync("/api/v1/users",
            new { email = Email, displayName = "Owner", role = "Owner", password = Password });

        if (registered.StatusCode != HttpStatusCode.Created)
            throw new InvalidOperationException(
                $"The first account did not bootstrap ({(int)registered.StatusCode}).");

        var signedIn = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = Email, password = Password });

        if (!signedIn.IsSuccessStatusCode)
            throw new InvalidOperationException($"Sign-in failed ({(int)signedIn.StatusCode}).");

        return client;
    }
}
