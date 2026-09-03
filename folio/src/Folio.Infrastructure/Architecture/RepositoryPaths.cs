namespace Folio.Infrastructure.Architecture;

/// <summary>
/// Finds <c>docs/VERIFICATION.md</c> by walking up from the running assembly to the solution.
///
/// <para>Null when it is not there, which is the normal case for a published deployment - the
/// docs folder is not part of the app. The endpoint then reports the layers and the enforced
/// rules with no totals, rather than failing: a partial honest answer beats a 500.</para>
/// </summary>
public sealed class RepositoryPaths : IWebHostPaths
{
    private readonly Lazy<string?> _verification = new(Locate);

    public string? Verification => _verification.Value;

    private static string? Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "docs", "VERIFICATION.md");
            if (File.Exists(candidate)) return candidate;

            directory = directory.Parent;
        }

        return null;
    }
}
