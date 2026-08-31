using System.Text.RegularExpressions;
using Folio.TestKit;

namespace Folio.Guardrails;

/// <summary>
/// Everything the domain can do, something outside it can reach.
///
/// <para>A rule the model enforces and no caller can trigger is not a feature: it is a field that
/// reads as finished in the schema, in the type and in the domain tests, and is discovered only
/// by somebody trying to use it. This has happened here repeatedly and never once failed a build.
/// A portfolio could hold its own meta description with no route to set one; awards had a type, a
/// column, a limit and no way in; the focal point that exists so a portrait is not centre-cropped
/// could not be set by anyone.</para>
///
/// <para>So the check runs the other way round from the usual one: it walks every public
/// Result-returning method on the domain and looks for a call to it in the application or
/// infrastructure layers. What it cannot see - reflection over method bodies would need IL
/// walking, and would still miss a call made through an interface - it makes up for by being
/// blunt: a name that appears nowhere is unreachable, and a name that appears is at least
/// wired.</para>
///
/// <para>Exceptions are declared with the reason, because a list of names with no reasons becomes
/// a place to hide a gap.</para>
/// </summary>
public static class ReachabilityRules
{
    /// <summary>
    /// Domain mutators that legitimately have no caller outside the domain, and why. Anything
    /// added here needs a reason that survives being read aloud.
    /// </summary>
    private static readonly Dictionary<string, string> Allowed = new()
    {
        ["AddFacet"] =
            "SetFacet is the route; Add exists so a caller that means 'this must not already be "
            + "there' can say so, and the editor never means that.",
        ["ReplaceFacets"] =
            "A whole-collection swap used when building an item in one go, which nothing outside "
            + "does: the API sets one facet at a time because that is how an editor works.",
    };

    public static void Run()
    {
        Check.Section("Reachability / every domain rule has a way in");

        var root = RepositoryRoot();
        if (root is null)
        {
            Check.True(false, "the repository root was located so the layers can be read");
            return;
        }

        var domain = Path.Combine(root, "folio", "src", "Folio.Domain");
        var callers = Read(Path.Combine(root, "folio", "src", "Folio.Application"))
                      + Read(Path.Combine(root, "folio", "src", "Folio.Infrastructure"));

        Check.True(callers.Length > 0, "the application and infrastructure layers were read");

        var mutators = Mutators(domain);
        Check.True(mutators.Count > 20, $"the domain was walked and reports {mutators.Count} mutators");

        var unreachable = mutators
            .Where(m => !Regex.IsMatch(callers, $@"\.{Regex.Escape(m)}\s*\("))
            .Where(m => !Allowed.ContainsKey(m))
            .OrderBy(m => m, StringComparer.Ordinal)
            .ToList();

        Check.True(unreachable.Count == 0,
            unreachable.Count == 0
                ? "every domain rule can be reached from outside the domain"
                : "these domain rules cannot be reached by any caller, so nothing can use them - "
                  + string.Join(", ", unreachable));

        // The exception list rots the same way any list does: an allowance for a method that no
        // longer exists reads as considered when it is only stale.
        var stale = Allowed.Keys.Where(m => !mutators.Contains(m)).OrderBy(m => m, StringComparer.Ordinal).ToList();
        Check.True(stale.Count == 0,
            stale.Count == 0
                ? "no allowance is kept for a method the domain no longer has"
                : $"these allowances outlived their methods - {string.Join(", ", stale)}");
    }

    /// <summary>
    /// Public methods returning <c>Result</c> or <c>Result&lt;T&gt;</c>. Factories are excluded:
    /// <c>Create</c> is called everywhere and would only ever match itself.
    /// </summary>
    private static HashSet<string> Mutators(string domain) =>
        Directory.EnumerateFiles(domain, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(
                File.ReadAllText(f),
                @"public\s+(?:static\s+)?(?:Result|Result<[^>]+>)\s+(\w+)\s*\("))
            .Select(m => m.Groups[1].Value)
            .Where(n => n is not ("Create" or "Fail" or "Ok"))
            .ToHashSet(StringComparer.Ordinal);

    private static string Read(string directory) =>
        Directory.Exists(directory)
            ? string.Concat(Directory
                .EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                            && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                .Select(File.ReadAllText))
            : string.Empty;

    private static string? RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;

        return directory?.Parent?.FullName;
    }
}
