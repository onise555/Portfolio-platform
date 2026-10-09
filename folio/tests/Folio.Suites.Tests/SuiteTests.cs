using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace Folio.Suites.Tests;

/// <summary>
/// Makes <c>dotnet test</c> tell the truth.
///
/// <para>The four suites are console executables with no test adapter, so <c>dotnet test</c>
/// found nothing and exited zero - a green tick over an empty run, which is worse than no
/// command at all, because it is the command every tool and every newcomer reaches for first.
/// It is also why a mutation testing run could never be set up: Stryker drives
/// <c>dotnet test</c>, and there was nothing there to drive.</para>
///
/// <para>Each suite is run as its own process rather than called in-process. The suites share a
/// static <c>Check</c> counter and run in a fixed order that the runner scripts define; invoking
/// four entry points inside one process would make their results depend on each other. Running
/// them the way <c>run-tests.sh</c> does means the two entry points cannot disagree about what
/// passed - which is the only property that makes this adapter worth having.</para>
/// </summary>
public sealed class SuiteTests
{
    private readonly ITestOutputHelper _output;

    public SuiteTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData("Folio.Domain.Tests")]
    [InlineData("Folio.Application.Tests")]
    [InlineData("Folio.Infrastructure.Tests")]
    [InlineData("Folio.Guardrails.Tests")]
    public void SuitePasses(string suite)
    {
        // Each suite runs from its own build output, not from this project's. A project
        // reference copies the executable here but not its runtime configuration, so running the
        // copy fails in ways that have nothing to do with the suite - which is exactly the kind
        // of false red that would teach somebody to ignore this command.
        var executable = LocateSuite(suite);

        Assert.True(executable is not null,
            $"{suite} has no build output. It is referenced by this project, so this means the "
            + "build did not produce it - not that the suite failed.");

        CarryMutatedDomain(executable!);

        var process = Process.Start(new ProcessStartInfo(executable!)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(executable)!
        })!;

        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        _output.WriteLine(stdout);
        if (stderr.Length > 0) _output.WriteLine(stderr);

        // The suite's own summary line is the assertion message, so a failure here reads the way
        // it reads in the runner rather than as "exit code 1".
        var summary = stdout
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .LastOrDefault(l => l.Contains("passed,", StringComparison.Ordinal))
            ?.Trim() ?? "no summary line";

        Assert.True(process.ExitCode == 0, $"{suite}: {summary}");
    }

    /// <summary>
    /// Walks up to the solution and back down into the suite's own bin directory, taking the
    /// newest matching build. Configuration is not assumed: a Release run must find the Release
    /// output, and hard-coding Debug is how an adapter silently tests yesterday's binary.
    /// </summary>
    /// <summary>
    /// Lets a mutant reach the tests that would kill it.
    ///
    /// <para>BUILD-PLAN H9. Stryker injects one Folio.Domain.dll carrying every mutant into THIS
    /// project's output and switches a mutant on through an environment variable the test process
    /// passes to its children. The suites run from their own output, which holds the build's copy,
    /// so the first run scored 0.00 %: seventeen mutants of Slug.cs, seventeen survivors, and not
    /// one of them had been loaded. Carrying the assembly beside this adapter across to the suite
    /// before it starts is the whole difference. Outside Stryker both copies came from the same
    /// build and nothing is copied.</para>
    /// </summary>
    private static void CarryMutatedDomain(string executable)
    {
        var mutated = Path.Combine(AppContext.BaseDirectory, "Folio.Domain.dll");
        var target = Path.Combine(Path.GetDirectoryName(executable)!, "Folio.Domain.dll");

        if (!File.Exists(mutated) || !File.Exists(target)) return;
        if (File.ReadAllBytes(mutated).AsSpan().SequenceEqual(File.ReadAllBytes(target))) return;

        File.Copy(mutated, target, overwrite: true);
    }

    private static string? LocateSuite(string suite)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;

        if (directory is null) return null;

        var bin = Path.Combine(directory.FullName, "tests", suite, "bin");
        if (!Directory.Exists(bin)) return null;

        return Directory
            .EnumerateFiles(bin, suite + Extension, SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    private static string Extension => OperatingSystem.IsWindows() ? ".exe" : string.Empty;
}
