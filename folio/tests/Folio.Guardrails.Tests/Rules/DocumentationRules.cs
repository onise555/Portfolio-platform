using System.Reflection;
using System.Text.RegularExpressions;
using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.TestKit;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Folio.Guardrails;

/// <summary>
/// Compares the numbers the documents state against the ones the system reports.
///
/// <para>Every count in prose rots. BACKEND-MAP claimed 493 checks and 199 application
/// checks when the real figures were 494 and 200; it claimed 139 domain types and 43 enums
/// against 151 and 44; and it asserted a `LocalizedText` primitive that has never existed.
/// None of that was noticed for months, because nothing was watching.</para>
///
/// <para>This is the same argument as the rest of the suite, turned on the documentation:
/// anything that has to be remembered is eventually forgotten, and a test is the cheapest
/// place to catch it. A stale figure now fails a run instead of misleading a reader.</para>
/// </summary>
public static class DocumentationRules
{
    public static void Run(FolioAppFactory app)
    {
        Check.Section("Documentation / stated numbers match the system");

        var root = RepositoryRoot();
        if (root is null)
        {
            Check.True(false, "the repository root was located so the documents can be read");
            return;
        }

        var map = ReadOrEmpty(Path.Combine(root, "docs", "BACKEND-MAP.md"));
        var claude = ReadOrEmpty(Path.Combine(root, "CLAUDE.md"));

        Check.True(map.Length > 0 && claude.Length > 0,
            "BACKEND-MAP.md and CLAUDE.md were found and read");

        // Endpoints the API defines, excluding the four infrastructure routes that exist for
        // probes and documentation rather than for a caller: /, /health and the two /healthz.
        var routes = app.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Select(e => (e.RoutePattern.RawText ?? string.Empty).Trim('/'))
            .Where(r => !r.Equals(string.Empty, StringComparison.Ordinal)
                        && !r.StartsWith("health", StringComparison.OrdinalIgnoreCase)
                        && !r.StartsWith("swagger", StringComparison.OrdinalIgnoreCase))
            .Count();

        var application = typeof(ICommandHandler<,>).Assembly;
        var domain = typeof(AggregateRoot<>).Assembly;

        var useCases = application.GetTypes()
            .Count(t => t is { IsAbstract: false, IsInterface: false }
                        && t.GetInterfaces().Any(i => i.IsGenericType
                            && (i.GetGenericTypeDefinition() == typeof(ICommand<>)
                                || i.GetGenericTypeDefinition() == typeof(IQuery<>))));

        var enums = domain.GetTypes().Count(t => t.IsEnum && t.IsPublic);

        // A domain type is something a reader can name: an aggregate, an entity, a value
        // object, an identifier, a domain event. Enums are counted separately because the
        // documents count them separately, and delegates are plumbing.
        var domainTypes = domain.GetTypes().Count(t =>
            t.IsPublic
            && !t.IsEnum
            && !typeof(Delegate).IsAssignableFrom(t)
            && !t.Name.Contains('<', StringComparison.Ordinal));

        // An aggregate is counted by its root, not by each TPH branch beneath it: the three
        // WorkItem subtypes are one aggregate with three shapes, which is what the documents mean.
        var aggregates = domain.GetTypes()
            .Where(IsAggregateRoot)
            .Count(t => t.BaseType is null || !IsAggregateRoot(t.BaseType));

        Compare(map, @"(\d+)\s+endpoints", routes, "endpoints", "BACKEND-MAP");
        Compare(map, @"(\d+)\s+use cases", useCases, "use cases", "BACKEND-MAP");
        Compare(map, @"(\d+)\s+enums", enums, "enums", "BACKEND-MAP");
        Compare(map, @"(\d+)\s+domain types", domainTypes, "domain types", "BACKEND-MAP");
        Compare(claude, @"(\d+)\s+Minimal API endpoints", routes, "endpoints", "CLAUDE.md");
        Compare(claude, @"(\d+)\s+types", domainTypes, "domain types", "CLAUDE.md");
        Compare(claude, @"(\d+)\s+enums", enums, "enums", "CLAUDE.md");
        Compare(claude, @"(\d+)\s+use cases", useCases, "use cases", "CLAUDE.md");

        // Written as a word in the documents, and about to become sixteen, so the count is
        // reported rather than matched — parsing English is not what this rule is for.
        Check.True(aggregates == 13, $"the domain reports {aggregates} aggregate roots (documents say thirteen)");

        // Suite totals belong to the runner, which recomputes them, and not to prose, which
        // does not. Asserting their absence is what keeps ADR-14's "link, do not restate"
        // from being a convention that only holds while someone remembers it.
        var restated = Regex.Match(map + claude, @"\d+\s+checks");
        Check.True(!restated.Success,
            restated.Success
                ? $"BACKEND-MAP or CLAUDE.md restates a suite total (\"{restated.Value}\") that docs/VERIFICATION.md owns"
                : "no authored document restates a suite total that docs/VERIFICATION.md owns");

        // The claim that started this rule. It is asserted by absence, which is the only way
        // to state "this does not exist" as a test.
        Check.True(domain.GetTypes().All(t => t.Name != "LocalizedText")
                   && !map.Contains("LocalizedText primitive exists", StringComparison.Ordinal)
                   && !claude.Contains("`LocalizedText` exists", StringComparison.Ordinal),
            "no document claims a LocalizedText primitive while the domain has none");
    }

    private static void Compare(string document, string pattern, int actual, string subject, string where)
    {
        var match = Regex.Match(document, pattern, RegexOptions.IgnoreCase);

        if (!match.Success)
        {
            Check.True(false, $"{where} states a count of {subject}");
            return;
        }

        var stated = int.Parse(match.Groups[1].Value);

        Check.True(stated == actual,
            stated == actual
                ? $"{where} states {stated} {subject}, and the system reports {actual}"
                : $"{where} states {stated} {subject} but the system reports {actual}");
    }

    private static bool IsAggregateRoot(Type type)
    {
        for (var t = type.BaseType; t is not null; t = t.BaseType)
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(AggregateRoot<>))
                return true;

        return false;
    }

    /// <summary>The solution sits in <c>folio/</c>; the documents sit beside it.</summary>
    private static string? RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;

        return directory?.Parent?.FullName;
    }

    private static string ReadOrEmpty(string path) =>
        File.Exists(path) ? File.ReadAllText(path) : string.Empty;
}
