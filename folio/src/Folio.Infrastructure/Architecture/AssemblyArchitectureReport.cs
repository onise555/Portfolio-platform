using System.Reflection;
using System.Text.RegularExpressions;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;

namespace Folio.Infrastructure.Architecture;

/// <summary>
/// Describes the system by reading the assemblies that are running and the verification file the
/// test runner wrote.
///
/// <para>ARCHITECTURE 13.1 specifies a Roslyn artifact produced at build time. This does not do
/// that, deliberately: a generated file is stale the moment somebody forgets to regenerate it,
/// and a portfolio page whose whole argument is "this is checked automatically" cannot afford to
/// be the one thing nobody checked. Reading the loaded assemblies gives an answer that is wrong
/// only if the deployment itself is wrong.</para>
///
/// <para>The responsibilities are prose and therefore <em>could</em> drift - so they describe the
/// layer's role, which changes about once a year, rather than its contents, which change daily.
/// The dependency edges beside them are read, not typed.</para>
/// </summary>
public sealed class AssemblyArchitectureReport : IArchitectureReport
{
    private static readonly (string Name, string Responsibility)[] Responsibilities =
    [
        ("Folio.Domain", "Aggregates, value objects and the invariants that define them. Depends on nothing."),
        ("Folio.Application", "Use cases, ports and the behaviour chain. Knows interfaces, never implementations."),
        ("Folio.Infrastructure", "EF Core, the outbox, media storage and every outward integration."),
        ("Folio.Api", "Minimal API endpoints, authentication, rate limiting and the response shape."),
    ];

    private readonly IWebHostPaths _paths;

    public AssemblyArchitectureReport(IWebHostPaths paths) => _paths = paths;

    public async Task<ArchitectureDto> Describe(CancellationToken ct)
    {
        var layers = Responsibilities
            .Select(r =>
            {
                var assembly = Load(r.Name);

                // Only Folio references. The framework ones are noise here: nobody reading a
                // portfolio needs to know that Domain references System.Runtime.
                var edges = assembly is null
                    ? Array.Empty<string>()
                    : assembly.GetReferencedAssemblies()
                        .Select(a => a.Name)
                        .Where(n => n is not null && n.StartsWith("Folio.", StringComparison.Ordinal))
                        .Select(n => n!)
                        .OrderBy(n => n, StringComparer.Ordinal)
                        .ToArray();

                return new LayerDto(r.Name, r.Responsibility, edges);
            })
            .ToList();

        var (suites, total, verifiedAt) = await ReadVerification(ct);

        return new ArchitectureDto(
            "Clean Architecture with a hand-rolled CQRS layer. Dependencies point inward only: "
            + "Domain references no other Folio assembly, and every rule below is enforced by a "
            + "test rather than by convention.",
            layers,
            EnforcedRules(),
            suites,
            total,
            verifiedAt,
            ErrorCodes: Folio.Application.Common.ErrorCatalogue.All.Count);
    }

    /// <summary>
    /// The rules that fail a build rather than a review. Each names the suite that enforces it,
    /// so a reader can check the claim against the repository instead of taking it on trust.
    /// </summary>
    private static IReadOnlyList<EnforcedRuleDto> EnforcedRules() =>
    [
        new("Domain references no other Folio assembly", "ArchitectureRules"),
        new("Application depends on interfaces, never on Infrastructure", "ArchitectureRules"),
        new("Every owner-scoped route carries an authorization requirement", "AuthorizationRules"),
        new("Every stated count in the documentation matches the running system", "DocumentationRules"),
        new("Every reference to shared data is counted before it can be deleted", "ReferenceRules"),
        new("Every domain rule has a caller that can reach it", "ReachabilityRules"),
        new("Every work item's projection rows match its stored JSON", "ProjectionParityTests"),
        new("Both migration sets apply to a real database and stay in step", "SqlServerTests"),
        new("The model has not drifted from the migrations", "MigrationTests"),
    ];

    private static Assembly? Load(string name)
    {
        try
        {
            return Assembly.Load(name);
        }
        catch (Exception ex) when (ex is FileNotFoundException or BadImageFormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// The totals the test runner wrote on its last green run. Parsed rather than recomputed:
    /// running the suite to answer a web request would be absurd, and the file is the artifact
    /// that already exists for exactly this.
    /// </summary>
    private async Task<(IReadOnlyList<SuiteResultDto>, int, DateTimeOffset?)> ReadVerification(
        CancellationToken ct)
    {
        var path = _paths.Verification;

        if (path is null || !File.Exists(path))
            return (Array.Empty<SuiteResultDto>(), 0, null);

        var text = await File.ReadAllTextAsync(path, ct);

        var rows = Regex.Matches(text, @"\|\s*`?(Folio\.[\w.]+)`?\s*\|\s*(\d+)\s*\|")
            .Select(m => new SuiteResultDto(m.Groups[1].Value, int.Parse(m.Groups[2].Value)))
            .ToList();

        var total = Regex.Match(text, @"\*\*Total\*\*\s*\|\s*\*\*(\d+)\*\*");

        return (rows,
            total.Success ? int.Parse(total.Groups[1].Value) : rows.Sum(r => r.Checks),
            new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero));
    }
}

/// <summary>
/// Where the verification artifact lives. Behind an interface so the report can be tested
/// without a web host and without assuming a directory layout.
/// </summary>
public interface IWebHostPaths
{
    string? Verification { get; }
}
