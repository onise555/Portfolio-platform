using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Repositories;

/// <summary>
/// The <c>GitHub</c> section. A token raises the rate limit and reads the owner's private
/// repositories; without one, public repositories are read at GitHub's anonymous limit, which
/// is plenty for an owner drafting one piece at a time.
/// </summary>
public sealed class GitHubOptions
{
    public string? Token { get; set; }
    public string ApiBase { get; set; } = "https://api.github.com";
}

/// <summary>
/// Three GET requests against the REST API: the repository, its languages, its README raw.
/// Every failure is a null the use case names; the owner is told the piece can be made by hand.
/// </summary>
public sealed class GitHubRepositoryReader : IRepositoryReader
{
    private readonly HttpClient _http;
    private readonly IOptions<GitHubOptions> _options;
    private readonly ILogger<GitHubRepositoryReader> _logger;

    public GitHubRepositoryReader(HttpClient http, IOptions<GitHubOptions> options, ILogger<GitHubRepositoryReader> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public bool Supports(WebUrl repository) => Parse(repository) is not null;

    public async Task<RepositorySnapshot?> Read(WebUrl repository, CancellationToken ct)
    {
        if (Parse(repository) is not var (owner, name)) return null;

        try
        {
            var repo = await Get<RepoRow>($"repos/{owner}/{name}", "application/vnd.github+json", ct);
            if (repo is null) return null;

            var languages = await Get<Dictionary<string, long>>($"repos/{owner}/{name}/languages", "application/vnd.github+json", ct)
                            ?? new Dictionary<string, long>();

            string? readme = null;
            using (var request = Request($"repos/{owner}/{name}/readme", "application/vnd.github.raw+json"))
            using (var response = await _http.SendAsync(request, ct))
            {
                if (response.IsSuccessStatusCode) readme = await response.Content.ReadAsStringAsync(ct);
            }

            return new RepositorySnapshot(
                repo.Name ?? name, repo.Description, readme, string.IsNullOrWhiteSpace(repo.Homepage) ? null : repo.Homepage,
                languages, repo.Topics ?? new List<string>(), repo.StargazersCount, repo.ForksCount, repo.PushedAt);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or Polly.ExecutionRejectedException or JsonException)
        {
            _logger.LogInformation(e, "Repository {Owner}/{Name} could not be read.", owner, name);
            return null;
        }
    }

    private async Task<T?> Get<T>(string path, string accept, CancellationToken ct) where T : class
    {
        using var request = Request(path, accept);
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogInformation("GitHub answered {Status} for {Path}.", (int)response.StatusCode, path);
            return null;
        }
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
    }

    private HttpRequestMessage Request(string path, string accept)
    {
        var options = _options.Value;
        var request = new HttpRequestMessage(HttpMethod.Get, $"{options.ApiBase.TrimEnd('/')}/{path}");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Folio", "1.0"));
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrWhiteSpace(options.Token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Token);
        return request;
    }

    /// <summary>github.com/{owner}/{repo}, with or without .git, a trailing slash, or a path below it.</summary>
    public static (string Owner, string Name)? Parse(WebUrl repository)
    {
        if (!Uri.TryCreate(repository.Value, UriKind.Absolute, out var uri)) return null;
        if (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) && !uri.Host.Equals("www.github.com", StringComparison.OrdinalIgnoreCase))
            return null;

        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return null;

        var name = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1];
        if (parts[0].Length == 0 || name.Length == 0) return null;
        return (parts[0], name);
    }

    private sealed record RepoRow(
        string? Name, string? Description, string? Homepage,
        [property: System.Text.Json.Serialization.JsonPropertyName("stargazers_count")] int StargazersCount,
        [property: System.Text.Json.Serialization.JsonPropertyName("forks_count")] int ForksCount,
        [property: System.Text.Json.Serialization.JsonPropertyName("pushed_at")] DateTimeOffset? PushedAt,
        List<string>? Topics);
}
