using System.Text.RegularExpressions;
using Folio.TestKit;

namespace Folio.Guardrails;

/// <summary>
/// The migrations, read as text, for the one class of fault no test in this repository can reach.
///
/// <para>Every other suite runs against SQLite built with <c>EnsureCreated</c>, which asks the
/// model for a schema and never executes a migration. So a migration can be wrong in any way at
/// all and every one of the two-thousand-odd checks stays green: the file is simply never run.
/// The first execution is the deploy, against the customer's data, which is the worst possible
/// place to discover it. ADR-19 exists about exactly this gap.</para>
///
/// <para>This reads the files instead. It cannot catch everything a migration can get wrong, and
/// it does not pretend to - it catches the specific mistake EF's scaffolder makes every single
/// time, which has now been made three times here: <c>ContentLanguage</c>, <c>ShareLinkFilter</c>
/// and <c>ShareLinkPitch</c>. Twice it was caught by hand while reading the diff. Reading a diff
/// is not a control.</para>
/// </summary>
public static class MigrationRules
{
    public static void Run()
    {
        Check.Section("Migrations / a backfill is a value the reader can read");

        var root = RepositoryRoot();
        if (root is null)
        {
            Check.True(false, "the repository root was located so the migrations can be read");
            return;
        }

        var files = Directory
            .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => f.Contains("Folio.Migrations.", StringComparison.Ordinal))
            .Where(f => !f.EndsWith(".Designer.cs", StringComparison.Ordinal))
            .Where(f => !f.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        // A guard over an empty set passes and proves nothing, which is the shape of every
        // guardrail that has ever quietly stopped working.
        Check.True(files.Count > 0, $"there are {files.Count} migration(s) to read");

        // A column whose name ends in Json holds a document, and every one of them is read back
        // through JsonStore.Read<T> on the very next request that touches the row. The empty
        // string is not a JSON document: it throws, for every row that existed before the
        // migration ran, on the first read after deploy.
        var jsonColumn = new Regex(
            @"AddColumn<string>\s*\((?<args>[^;]*?)\)\s*;",
            RegexOptions.Singleline | RegexOptions.Compiled);

        var offenders = new List<string>();
        var checkedColumns = 0;

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);

            foreach (Match match in jsonColumn.Matches(text))
            {
                var args = match.Groups["args"].Value;

                var name = Regex.Match(args, @"name:\s*""(?<n>[^""]+)""").Groups["n"].Value;
                if (!name.EndsWith("Json", StringComparison.Ordinal)) continue;

                checkedColumns++;

                // Nullable columns need no backfill at all: the existing rows get NULL, and a
                // converter that maps NULL is a separate decision the model makes.
                if (Regex.IsMatch(args, @"nullable:\s*true")) continue;

                var backfill = Regex.Match(args, @"defaultValue:\s*""(?<v>[^""]*)""");

                if (!backfill.Success)
                {
                    offenders.Add($"{Path.GetFileName(file)}: {name} is NOT NULL with no defaultValue, "
                                  + "so every existing row gets a value the reader was never shown");
                    continue;
                }

                var value = backfill.Groups["v"].Value;

                if (value.Length == 0)
                    offenders.Add($"{Path.GetFileName(file)}: {name} is backfilled with the empty "
                                  + "string, which is not JSON - JsonStore.Read will throw on the "
                                  + "first read of every row that existed before this migration. "
                                  + "Use the document the writer produces for the empty value "
                                  + "(often \"{}\").");
            }
        }

        Check.True(checkedColumns > 0,
            $"{checkedColumns} JSON column(s) were examined - a scan that finds none is not a scan");

        Check.True(offenders.Count == 0,
            offenders.Count == 0
                ? $"every JSON column is backfilled with something readable ({checkedColumns} checked)"
                : "these backfills cannot be read back: " + string.Join(" | ", offenders));
    }

    private static string? RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;

        return directory?.FullName;
    }
}
