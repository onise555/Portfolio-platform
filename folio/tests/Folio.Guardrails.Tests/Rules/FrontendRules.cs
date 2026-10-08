using System.Text.RegularExpressions;
using Folio.TestKit;

namespace Folio.Guardrails;

/// <summary>
/// The front end, held to the map that places its fields.
///
/// <para>FIELD-COVERAGE.md says which component shows each public field, and
/// <c>EveryPublicFieldHasAHome</c> holds that map to the contract. This is the other half of
/// FRONTEND-DESIGN §18 control 1: a component the map names must exist as a file, and once it
/// exists it must read the fields the map assigns to it. Otherwise the map is a plan and the
/// mock-up's mistake - a page that looks complete while ignoring half the data - returns one
/// component at a time.</para>
///
/// <para>A component the map names that is not built yet is reported, not failed: the map is
/// written ahead of the code, and this rule is what turns each row from a promise into a check
/// the day the file appears. A built component that omits a field it is assigned fails, by
/// field and file.</para>
/// </summary>
public static class FrontendRules
{
    /// <summary>
    /// Names in the map that are not component selectors: services and files that carry a
    /// field to where it is used. Everything else is found by its <c>selector:</c>.
    /// </summary>
    private static readonly Dictionary<string, string> Files = new(StringComparer.Ordinal)
    {
        ["folio-seo"] = "folio-app/src/app/core/site/seo.ts",
        ["folio-vocabulary"] = "folio-app/src/app/core/site/site.ts",
        ["folio-site"] = "folio-app/src/app/core/site/site.ts",
        ["folio-lens"] = "folio-app/src/app/public/shell/lens-switch.ts",
        ["folio-cover"] = "folio-app/projects/design/src/lib/components/work-card.ts",
    };

    /// <summary>
    /// Fields a component consumes under another name, with the reason. Kept short on purpose:
    /// the honest fix is usually to read the field by its name.
    /// </summary>
    private static readonly Dictionary<string, string> ReadAs = new(StringComparer.Ordinal)
    {
        // The card takes the resolved cover apart into inputs; the caller reads the fields.
        ["CoverImageDto.url"] = "folio-app/src/app/public/sections/work-section.ts",
        // The alt text is read where the cover is taken apart, once, for every card and frame.
        ["CoverImageDto.altText"] = "folio-app/src/app/public/media/cover.ts",
        ["CoverImageDto.width"] = "folio-app/src/app/public/media/media.ts",
        ["CoverImageDto.height"] = "folio-app/src/app/public/media/media.ts",
        ["CoverImageDto.placeholder"] = "folio-app/src/app/public/media/media.ts",
    };

    public static void FieldCoverageIsBuilt()
    {
        Check.Section("Frontend / the components the coverage map names read the fields it gives them");

        var root = RepositoryRoot();
        if (root is null)
        {
            Check.True(false, "the repository root was located");
            return;
        }

        var map = Path.Combine(root, "docs", "FIELD-COVERAGE.md");
        var app = Path.Combine(root, "folio-app");
        if (!File.Exists(map) || !Directory.Exists(app))
        {
            Check.True(false, "FIELD-COVERAGE.md and folio-app are both on disk");
            return;
        }

        // Every TypeScript source, indexed by the selector it declares.
        var sources = Directory.EnumerateFiles(Path.Combine(app, "src"), "*.ts", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(app, "projects"), "*.ts", SearchOption.AllDirectories))
            .Where(f => !f.EndsWith(".spec.ts", StringComparison.Ordinal))
            .ToDictionary(f => f, File.ReadAllText, StringComparer.OrdinalIgnoreCase);

        var bySelector = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (file, text) in sources)
            foreach (Match m in Regex.Matches(text, @"selector:\s*'([a-z][a-z0-9-]*)'"))
                bySelector[m.Groups[1].Value] = file;

        foreach (var (name, relative) in Files)
        {
            var full = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full)) bySelector[name] = full;
        }

        var row = new Regex(@"^\|\s*`(?<schema>\w+)`\s*\|(?<fields>[^|]+)\|(?<where>[^|]*)\|\s*$");
        var named = new SortedSet<string>(StringComparer.Ordinal);
        var unbuilt = new SortedSet<string>(StringComparer.Ordinal);
        var missing = new List<string>();
        var checkedFields = 0;

        foreach (var line in File.ReadLines(map))
        {
            var m = row.Match(line);
            if (!m.Success) continue;

            var where = m.Groups["where"].Value;
            if (where.TrimStart().StartsWith("mechanics", StringComparison.Ordinal)
                || where.TrimStart().StartsWith("spec", StringComparison.Ordinal)
                || where.TrimStart().StartsWith("head", StringComparison.Ordinal))
                continue;

            var components = Regex.Matches(where, @"`(folio-[a-z0-9-]+)`").Select(c => c.Groups[1].Value).Distinct().ToList();
            if (components.Count == 0) continue;

            foreach (var c in components) named.Add(c);

            var built = components.Where(bySelector.ContainsKey).ToList();
            foreach (var c in components.Except(built)) unbuilt.Add(c);
            if (built.Count == 0) continue;

            var schema = m.Groups["schema"].Value;
            foreach (Match f in Regex.Matches(m.Groups["fields"].Value, @"`(\w+)`"))
            {
                var field = f.Groups[1].Value;
                checkedFields++;

                var candidates = built.Select(c => bySelector[c]).ToList();
                if (ReadAs.TryGetValue($"{schema}.{field}", out var elsewhere))
                    candidates.Add(Path.Combine(root, elsewhere.Replace('/', Path.DirectorySeparatorChar)));

                var read = candidates.Any(file =>
                    sources.TryGetValue(file, out var text)
                    && Regex.IsMatch(text, $@"\b{Regex.Escape(field)}\b"));

                if (!read)
                    missing.Add($"{schema}.{field} is not read by {string.Join(" or ", built)}");
            }
        }

        Check.True(named.Count > 0 && checkedFields > 0,
            $"the map names {named.Count} components; {named.Count - unbuilt.Count} exist and were checked "
            + $"against {checkedFields} field(s)");

        Check.True(missing.Count == 0,
            missing.Count == 0
                ? "every built component reads every field the map gives it"
                : $"{missing.Count} field(s) the map places on a built component that does not read them - "
                  + "the mock-up's mistake, one component at a time: "
                  + string.Join("; ", missing));

        // Reported, not failed. The list is the front end's remaining work, in the map's words.
        Check.True(true,
            unbuilt.Count == 0
                ? "and every component the map names is built"
                : $"{unbuilt.Count} component(s) the map names are not built yet: " + string.Join(", ", unbuilt));
    }

    private static string? RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;
        return directory?.Parent?.FullName;
    }
}
