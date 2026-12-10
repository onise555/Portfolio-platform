using System.Text.RegularExpressions;
using Folio.TestKit;

namespace Folio.Guardrails;

/// <summary>
/// docs/ROLES.md and the code say the same thing about who helps.
///
/// <para>A Collaborator is let into a use case by one of a handful of calls - the editor and
/// draft-editor reads of a portfolio or a piece, the shared library, the list of portfolios they
/// help on, or a work command that says <c>CollaboratorsMay => true</c>. Every handler that makes
/// one of those calls is a door, and the table in docs/ROLES.md is the list of doors the owner
/// agreed to. A handler that opens a door the table does not name fails here, and so does a name in
/// the table that no handler opens: either the code let someone in that nobody decided to, or the
/// document promises something the code does not do.</para>
/// </summary>
public static class RoleRules
{
    private static readonly string[] Doors =
    [
        "PortfolioAccess.ForEditor(",
        "WorkItemAccess.ForDraftEditor(",
        "WorkItemAccess.ForReader(",
        "MediaAccess.ForEditor(",
        "MediaAccess.LibraryOf(",
        "ListCollaboratingOn(",
        "CollaboratorsMay => true",
        // Any active account at all - which is a Collaborator too. The suppression list, the
        // integrations read and the media collections were let in this way and named nowhere; a
        // handler about the caller's own account says UserAccess.RequireSelf instead.
        "UserAccess.RequireActiveUser(",
    ];

    public static void Run()
    {
        Check.Section("Roles / every door a Collaborator can walk through is one docs/ROLES.md names");

        var root = RepositoryRoot();
        if (root is null)
        {
            Check.True(false, "the repository root was located");
            return;
        }

        var table = Path.Combine(root, "docs", "ROLES.md");
        var application = Path.Combine(root, "folio", "src", "Folio.Application");
        if (!File.Exists(table) || !Directory.Exists(application))
        {
            Check.True(false, "docs/ROLES.md and Folio.Application are both on disk");
            return;
        }

        var named = Regex.Matches(File.ReadAllText(table), @"^\|\s*`(\w+Handler)`\s*\|", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        var opened = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(application, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            var text = File.ReadAllText(file);
            var heads = Regex.Matches(text, @"(?:public|internal) sealed class (\w+)[^{]*\{");
            for (var i = 0; i < heads.Count; i++)
            {
                var start = heads[i].Index + heads[i].Length;
                var end = i + 1 < heads.Count ? heads[i + 1].Index : text.Length;
                var body = text[start..end];
                if (Doors.Any(d => body.Contains(d, StringComparison.Ordinal)))
                    opened.Add(heads[i].Groups[1].Value);
            }
        }

        Check.True(named.Count > 0 && opened.Count > 0,
            $"docs/ROLES.md names {named.Count} use cases a Collaborator may run; the code opens {opened.Count}");

        var unnamed = opened.Where(h => !named.Contains(h)).ToList();
        Check.True(unnamed.Count == 0,
            unnamed.Count == 0
                ? "every handler that lets a Collaborator in is one the owner agreed to"
                : "these handlers let a Collaborator in and docs/ROLES.md does not name them: " + string.Join(", ", unnamed));

        var unopened = named.Where(h => !opened.Contains(h)).OrderBy(h => h, StringComparer.Ordinal).ToList();
        Check.True(unopened.Count == 0,
            unopened.Count == 0
                ? "and every one the document names is a door the code really opens"
                : "docs/ROLES.md names these and no handler opens them: " + string.Join(", ", unopened));
    }

    private static string? RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;
        return directory?.Parent?.FullName;
    }
}
