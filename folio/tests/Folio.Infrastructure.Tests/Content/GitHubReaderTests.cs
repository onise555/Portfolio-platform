using System.Net;
using System.Text;
using Folio.Domain.Common;
using Folio.Infrastructure.Repositories;
using Folio.TestKit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>SPEC §3.5's reader against a scripted GitHub: three requests, the README raw, and every failure a null.</summary>
public static class GitHubReaderTests
{
    public static async Task Run()
    {
        Check.Section("Repository draft / GitHub addresses, read strictly");

        Check.True(GitHubRepositoryReader.Parse(WebUrl.Create("https://github.com/onise/folio").Value) == ("onise", "folio"),
            "owner and name from the plain address");
        Check.True(GitHubRepositoryReader.Parse(WebUrl.Create("https://www.github.com/onise/folio.git/").Value) == ("onise", "folio"),
            "with www, .git and a trailing slash");
        Check.True(GitHubRepositoryReader.Parse(WebUrl.Create("https://github.com/onise/folio/tree/main/src").Value) == ("onise", "folio"),
            "and from a path below the repository");
        Check.True(GitHubRepositoryReader.Parse(WebUrl.Create("https://github.com/onise").Value) is null
                   && GitHubRepositoryReader.Parse(WebUrl.Create("https://gitlab.com/onise/folio").Value) is null,
            "a profile page and another host are not repositories");

        Check.Section("Repository draft / three requests, the README raw");

        var github = new ScriptedGitHub();
        var reader = new GitHubRepositoryReader(new HttpClient(github), Options.Create(new GitHubOptions { Token = "ghp_test" }),
            NullLogger<GitHubRepositoryReader>.Instance);

        var repo = await reader.Read(WebUrl.Create("https://github.com/onise/folio").Value, default);
        Check.True(repo is { Name: "folio", Description: "A portfolio platform.", Stars: 12, Forks: 2 },
            "the repository row is read");
        Check.True(repo!.Languages["C#"] == 90_000 && repo.Languages["TypeScript"] == 40_000, "and its languages");
        Check.True(repo.Readme == "# Folio\n\nA portfolio platform.\n", "and its README, as raw Markdown rather than base64");
        Check.True(github.Requests.Count == 3 && github.Requests.All(r => r.Headers.Authorization?.Parameter == "ghp_test")
                   && github.Requests.All(r => r.Headers.UserAgent.Count > 0),
            $"three requests, each with the token and a user agent ({github.Requests.Count})");
        Check.True(github.Requests[2].Headers.Accept.Any(a => a.MediaType == "application/vnd.github.raw+json"),
            "the README asked for raw");

        Check.True(await reader.Read(WebUrl.Create("https://github.com/onise/private").Value, default) is null,
            "a repository GitHub answers 404 for is null");
        Check.True(await reader.Read(WebUrl.Create("https://gitlab.com/onise/folio").Value, default) is null,
            "and another host is null without a request");

        var noReadme = await reader.Read(WebUrl.Create("https://github.com/onise/bare").Value, default);
        Check.True(noReadme is { Readme: null } && noReadme.Languages.Count == 0,
            "a repository with no README and no languages still reads, with those absent");
    }

    private sealed class ScriptedGitHub : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            var path = request.RequestUri!.AbsolutePath;

            HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

            return Task.FromResult(path switch
            {
                "/repos/onise/folio" => Json("{\"name\":\"folio\",\"description\":\"A portfolio platform.\",\"homepage\":\"\",\"stargazers_count\":12,\"forks_count\":2,\"pushed_at\":\"2026-09-01T10:00:00Z\",\"topics\":[\"portfolio\"]}"),
                "/repos/onise/folio/languages" => Json("{\"C#\":90000,\"TypeScript\":40000}"),
                "/repos/onise/folio/readme" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("# Folio\n\nA portfolio platform.\n", Encoding.UTF8, "text/plain") },
                "/repos/onise/bare" => Json("{\"name\":\"bare\",\"stargazers_count\":0,\"forks_count\":0}"),
                "/repos/onise/bare/languages" => Json("{}"),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"message\":\"Not Found\"}", Encoding.UTF8, "application/json") },
            });
        }
    }
}
