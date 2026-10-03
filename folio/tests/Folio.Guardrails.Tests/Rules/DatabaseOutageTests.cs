using System.Net;
using System.Net.Http.Json;
using Folio.TestKit;

namespace Folio.Guardrails;

/// <summary>
/// SPEC 9's DB row, driven: the database goes away under a running application and a public
/// read answers 503 with a <c>Retry-After</c>, not 500.
///
/// <para>On a harness of its own, with the database at a path the test controls. After the
/// application has booted and answered once, the file is replaced by a directory of the same
/// name and the connection pool is cleared, so the next open fails the way an unmounted volume
/// or a restarting server fails: the connection cannot be made at all. That is the fault the
/// handler has to recognise, and it is a different fault from a query that is wrong.</para>
/// </summary>
public static class DatabaseOutageTests
{
    public static async Task Run()
    {
        Check.Section("Reliability / the database goes away and the API says so");

        var directory = Path.Combine(Path.GetTempPath(), $"folio-outage-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "folio.db");

        try
        {
            await using var app = new FolioAppFactory(new Dictionary<string, string>
            {
                ["ConnectionStrings:Folio"] = $"Data Source={file}",
            });

            var visitor = app.CreateClient();

            var before = await visitor.GetAsync("/api/v1/public/portfolios/nobody");
            Check.True(before.StatusCode == HttpStatusCode.NotFound,
                $"with the database present an unknown portfolio is a 404 ({(int)before.StatusCode})");

            // The outage. Pools are cleared first, or the open connections keep working against
            // the unlinked inode and the fault is never seen.
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(file);
            foreach (var sidecar in Directory.EnumerateFiles(directory, "folio.db-*"))
                File.Delete(sidecar);
            Directory.CreateDirectory(file);

            var during = await visitor.GetAsync("/api/v1/public/portfolios/nobody");

            Check.True(during.StatusCode == HttpStatusCode.ServiceUnavailable,
                during.StatusCode == HttpStatusCode.ServiceUnavailable
                    ? "with the database gone the same read answers 503"
                    : $"the same read answered {(int)during.StatusCode} - a client is told the "
                      + "application is broken, or told nothing, about the one failure it should wait out");

            var retryAfter = during.Headers.RetryAfter?.Delta?.TotalSeconds;
            Check.True(retryAfter is 5,
                retryAfter is 5
                    ? "and carries Retry-After: 5, which is what tells a client to wait rather than give up"
                    : $"Retry-After is {(retryAfter is null ? "absent" : retryAfter.ToString())}");

            var problem = await during.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            var code = problem.TryGetProperty("code", out var c) ? c.GetString() : null;

            Check.True(code == "db.unavailable",
                code == "db.unavailable"
                    ? "with the stable code db.unavailable, so a client can branch on it"
                    : $"the body carries code {code ?? "(none)"}");

            var ready = await visitor.GetAsync("/healthz/ready");
            Check.True(ready.StatusCode == HttpStatusCode.ServiceUnavailable,
                $"and readiness reports the same outage ({(int)ready.StatusCode})");

            var live = await visitor.GetAsync("/healthz/live");
            Check.True(live.IsSuccessStatusCode,
                $"while liveness still passes - the process is fine, the database is not ({(int)live.StatusCode})");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { /* a temp directory is not a finding */ }
        }
    }
}
