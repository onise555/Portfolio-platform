using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Folio.TestKit;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Guardrails;

/// <summary>
/// BUILD-PLAN C45: the API as a contract that is tested whole. Two rules. Every stable error
/// code the catalogue publishes is named by at least one test, so a code cannot be published
/// that nothing has ever provoked. And every owner-scoped operation refuses an anonymous caller
/// and another owner, over the wire, whatever its body - the authorization matrix, derived from
/// the route table rather than from a list somebody has to remember to extend.
/// </summary>
public static class ContractRules
{
    public static void EveryErrorCodeIsTested()
    {
        Check.Section("Contract / every published error code is provoked by a test");

        var root = RepositoryRoot();
        if (root is null)
        {
            Check.True(false, "the repository is on disk to be read");
            return;
        }

        var tests = Path.Combine(root, "folio", "tests");
        var named = new HashSet<string>(StringComparer.Ordinal);
        var literal = new Regex("\"([a-z][a-z0-9_]*\\.[a-z][a-z0-9_]*)\"", RegexOptions.Compiled);

        foreach (var file in Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;
            foreach (Match m in literal.Matches(File.ReadAllText(file)))
                named.Add(m.Groups[1].Value);
        }

        var published = Application.Common.ErrorCatalogue.All.Select(e => e.Code).ToList();
        var untested = published.Where(c => !named.Contains(c)).OrderBy(c => c, StringComparer.Ordinal).ToList();

        Check.True(published.Count > 400, $"the catalogue was read ({published.Count} codes)");
        Check.True(untested.Count == 0,
            untested.Count == 0
                ? $"every one of the {published.Count} published codes is named by a test"
                : $"{untested.Count} published codes no test provokes: {string.Join(", ", untested.Take(20))}"
                  + (untested.Count > 20 ? $" (+{untested.Count - 20} more)" : string.Empty));
    }

    /// <summary>
    /// Runs after the HTTP contract tests, on the same host: it makes its own two owners, so the
    /// matrix depends on nothing those tests left behind. Owner A owns a portfolio; owner B is
    /// signed in and tries every owner-scoped route against it; nobody is signed in and tries
    /// them all. Anonymous must be exactly 401 everywhere. Another owner must never get a
    /// success - 403 or 404 ordinarily, and a 400-class refusal of the body is tolerated, but a
    /// 2xx is a hole and a 5xx is a crash.
    /// </summary>
    public static async Task AuthorizationMatrix(FolioAppFactory app)
    {
        Check.Section("Contract / the authorization matrix, every owner-scoped route");

        // The two owners are registered through the use case rather than the route: the first
        // owner's password has been changed, reset and challenged by the contract tests by now,
        // and the matrix should not depend on where that story ended.
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Application.Abstractions.IUserRepository>();
            var anyOwner = (await users.List(default)).FirstOrDefault(u => u.Role == Domain.Users.UserRole.Administrator);
            Check.True(anyOwner is not null, "an administrator exists to register two owners");
            var register = scope.ServiceProvider.GetRequiredService<Application.Abstractions.ICommandHandler<Application.Users.RegisterUserCommand, Guid>>();
            foreach (var who in new[] { "matrix-a", "matrix-b" })
            {
                var made = await register.Handle(new Application.Users.RegisterUserCommand(
                    anyOwner!.Id.Value, $"{who}@example.com", who, "Owner", "matrix-correct-horse"), default);
                Check.True(made.IsSuccess, $"owner {who} exists ({(made.IsFailure ? made.Error.Code : "ok")})");
            }
        }

        var a = app.CreateDefaultClient(new DoubleSubmitHandler());
        Check.True((await a.PostAsJsonAsync("/api/v1/auth/login", new { email = "matrix-a@example.com", password = "matrix-correct-horse" })).IsSuccessStatusCode, "A signs in");
        await a.GetAsync("/api/v1/auth/me");
        var created = await a.PostAsJsonAsync("/api/v1/portfolios",
            new { slug = "matrix-a", fullName = "Matrix A", headline = "Owner A", email = "matrix-a@example.com" });
        Check.True(created.StatusCode == HttpStatusCode.Created, $"A owns a portfolio ({(int)created.StatusCode})");
        var portfolioId = await created.Content.ReadFromJsonAsync<Guid>();

        var b = app.CreateDefaultClient(new DoubleSubmitHandler());
        Check.True((await b.PostAsJsonAsync("/api/v1/auth/login", new { email = "matrix-b@example.com", password = "matrix-correct-horse" })).IsSuccessStatusCode, "B signs in");
        await b.GetAsync("/api/v1/auth/me");

        var anonymous = app.CreateDefaultClient(new DoubleSubmitHandler());

        var endpoints = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>() is not null)
            .Select(e => (Route: e.RoutePattern.RawText ?? string.Empty, Method: MethodOf(e), Form: AcceptsForm(e)))
            .Where(e => e.Method != "ANY")
            .Distinct()
            .OrderBy(e => e.Route, StringComparer.Ordinal).ThenBy(e => e.Method, StringComparer.Ordinal)
            .ToList();

        Check.True(endpoints.Count > 100, $"{endpoints.Count} owner-scoped operations were read from the route table");

        var notUnauthorized = new List<string>();
        var holes = new List<string>();
        var crashes = new List<string>();
        var strangerTried = 0;

        foreach (var (route, method, form) in endpoints)
        {
            var path = "/" + Fill(route, portfolioId);

            var anon = await anonymous.SendAsync(Request(method, path, form));
            if (anon.StatusCode != HttpStatusCode.Unauthorized)
                notUnauthorized.Add($"{method} {route} -> {(int)anon.StatusCode}");

            // A collection route with no id in it is every signed-in owner's: B listing B's own
            // portfolios is not a hole. Only a route that names something is somebody's.
            if (!route.Contains('{', StringComparison.Ordinal)) continue;
            strangerTried++;

            var stranger = await b.SendAsync(Request(method, path, form));
            if ((int)stranger.StatusCode is >= 200 and < 300) holes.Add($"{method} {route} -> {(int)stranger.StatusCode}");
            if ((int)stranger.StatusCode >= 500) crashes.Add($"{method} {route} -> {(int)stranger.StatusCode}");
        }

        Check.True(notUnauthorized.Count == 0,
            notUnauthorized.Count == 0
                ? $"all {endpoints.Count} owner-scoped operations answer 401 to nobody, whatever the body"
                : $"operations that answer an anonymous caller with something other than 401: {string.Join("; ", notUnauthorized.Take(12))}");
        Check.True(holes.Count == 0,
            holes.Count == 0
                ? $"and none of the {strangerTried} that name a resource lets another owner succeed against A's"
                : $"another owner succeeds against A's resources on: {string.Join("; ", holes.Take(12))}");
        Check.True(crashes.Count == 0,
            crashes.Count == 0
                ? "and none of them crashes on a stranger's request"
                : $"a stranger's request crashes: {string.Join("; ", crashes.Take(12))}");

        // A's own door still opens, or the matrix proved only that everything is closed.
        var own = await a.GetAsync($"/api/v1/portfolios/{portfolioId}");
        Check.True(own.IsSuccessStatusCode, $"while A reads A's own portfolio ({(int)own.StatusCode})");
    }

    /// <summary>A body of the kind the route binds - a form for an upload, JSON otherwise - so the refusal is about who, not what.</summary>
    private static HttpRequestMessage Request(string method, string path, bool form)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method is "POST" or "PUT" or "PATCH")
            request.Content = form ? new MultipartFormDataContent() : JsonContent.Create(new { });
        return request;
    }

    private static bool AcceptsForm(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Http.Metadata.IAcceptsMetadata>()
            .Any(a => a.ContentTypes.Any(t => t.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Route parameters become plausible values: guids for guid slots, A's portfolio where the route names one, a word elsewhere.</summary>
    private static string Fill(string route, Guid portfolioId) =>
        Regex.Replace(route.Trim('/'), @"\{([^}]+)\}", m =>
        {
            var spec = m.Groups[1].Value;
            var name = spec.Split(':')[0].TrimEnd('?');
            if (name.Equals("portfolioId", StringComparison.OrdinalIgnoreCase)) return portfolioId.ToString();
            if (spec.Contains(":guid", StringComparison.Ordinal) || name.EndsWith("Id", StringComparison.Ordinal)) return Guid.NewGuid().ToString();
            if (spec.Contains(":int", StringComparison.Ordinal) || spec.Contains(":long", StringComparison.Ordinal)) return "1";
            if (name.Equals("email", StringComparison.OrdinalIgnoreCase)) return "nobody@example.com";
            if (name.Equals("language", StringComparison.OrdinalIgnoreCase)) return "ka";
            if (name.Equals("kind", StringComparison.OrdinalIgnoreCase)) return "NewFeedback";
            return "probe";
        });

    private static string MethodOf(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods is { Count: 1 } methods ? methods[0] : "ANY";

    private static string? RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;
        return directory?.Parent?.FullName;
    }
}
