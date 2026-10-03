using System.Text.RegularExpressions;
using Folio.Api.Requests;
using Folio.Domain.Visits;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Guardrails;

/// <summary>
/// SPEC 4.1's privacy rule, held as a test: no IP, no fingerprint, no cookie, no recording.
///
/// <para>Each of these is a thing that could be added by a well-meaning change - a column for
/// debugging, a header read for geolocation, a field on the request "for later" - and nothing
/// about the system would fail. The table would still work, the endpoint would still answer 204,
/// and the privacy page would be wrong. So the rule reads the EF model, the endpoint's source,
/// the event's properties and the request contract, and refuses any of them that grows a place
/// an address could live.</para>
/// </summary>
public static class VisitRules
{
    /// <summary>
    /// Words that name something SPEC 4.1 says is never collected. Matched as whole words of a
    /// PascalCase name, so <c>PortfolioId</c> does not trip on <c>Ip</c> and <c>Viewport</c> does not either.
    /// </summary>
    private static readonly string[] Forbidden =
    {
        "Ip", "Address", "Fingerprint", "Agent", "UserAgent", "Email", "Phone", "Name",
        "Forwarded", "Remote", "Cookie", "Recording",
    };

    public static void Run(FolioAppFactory app)
    {
        Check.Section("Visits / the tables cannot hold an address");

        using var scope = app.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<FolioDbContext>().Model;

        foreach (var clr in new[] { typeof(VisitSession), typeof(VisitDailyRollup) })
        {
            var entity = model.FindEntityType(clr);

            Check.True(entity is not null, $"{clr.Name} is in the model");
            if (entity is null) continue;

            var table = entity.GetTableName() ?? clr.Name;
            var columns = entity.GetProperties().Select(p => p.GetColumnName()).ToList();

            Check.True(columns.Count >= 6, $"{table} has {columns.Count} columns: {string.Join(", ", columns)}");

            var offenders = columns.Where(c => Words(c).Any(w => Forbidden.Contains(w, StringComparer.Ordinal))).ToList();

            Check.True(offenders.Count == 0,
                offenders.Count == 0
                    ? $"and none of them is named like an address, a fingerprint or a person"
                    : $"these columns of {table} are named like something SPEC 4.1 says is never stored - "
                      + string.Join(", ", offenders));
        }

        Check.Section("Visits / the ingestion endpoint never reads the caller's address");

        var root = RepositoryRoot();
        var file = root is null ? null : Path.Combine(root, "folio", "src", "Folio.Api", "Endpoints", "VisitEndpoints.cs");
        var source = file is not null && File.Exists(file) ? File.ReadAllText(file) : string.Empty;

        Check.True(source.Length > 0, "VisitEndpoints.cs was read from disk");

        // The address lives on the connection and in the proxy header, and nowhere else. The
        // endpoint file must mention neither, in code or in a comment, because a comment is
        // where the next reader learns what is acceptable here.
        Check.True(!Regex.IsMatch(source, @"RemoteIpAddress|X-Forwarded-For|Connection\.|User-Agent|UserAgent"),
            "it reads nothing from the connection, the forwarding header or the user agent");

        Check.True(source.Contains("\"CF-IPCountry\"", StringComparison.Ordinal)
                   && source.Contains("Headers.Referer", StringComparison.Ordinal),
            "the country and the referrer are the two headers SPEC 4.1 names, and the only ones read");

        Check.True(source.Contains("CookielessAttribute", StringComparison.Ordinal),
            "and the endpoint declares itself cookieless, which exempts it from the antiforgery token cookie");

        Check.Section("Visits / the event the alert is built from carries no address");

        var eventProperties = typeof(HighIntentVisitor).GetProperties().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
        var expected = new[]
        {
            "PortfolioId", "SessionId", "Country", "ReferrerHost", "Minutes",
            "CaseStudiesRead", "CvDownloaded", "CurrentPath", "OccurredAt",
        }.OrderBy(n => n, StringComparer.Ordinal).ToList();

        Check.True(eventProperties.SequenceEqual(expected),
            eventProperties.SequenceEqual(expected)
                ? "HighIntentVisitor carries exactly the nine properties the notification sentence needs"
                : $"HighIntentVisitor has drifted from its contract: {string.Join(", ", eventProperties)}");

        Check.Section("Visits / the request contract has no field for an address");

        var requestFields = typeof(VisitBatchRequest).GetProperties().Select(p => p.Name).ToList();
        var leaky = requestFields.Where(f => Words(f).Any(w => Forbidden.Contains(w, StringComparer.Ordinal))).ToList();

        Check.True(requestFields.Count >= 6 && leaky.Count == 0,
            leaky.Count == 0
                ? $"VisitBatchRequest's {requestFields.Count} fields are buckets, counts and paths; unknown members are refused by the serializer"
                : "the request has grown a field for something never collected - " + string.Join(", ", leaky));

        Check.True(!requestFields.Contains("Country") && !requestFields.Contains("ReferrerHost"),
            "and the country and the referrer are not in the body - a client cannot claim either; the edge says");
    }

    private static IEnumerable<string> Words(string name) =>
        Regex.Split(name, @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])").Where(w => w.Length > 0);

    private static string? RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;

        return directory?.Parent?.FullName;
    }
}
