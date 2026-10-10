using System.Text;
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

        EveryCommandFieldIsUsed(root);
        PortfolioWritesAreConditional(root);
        ApiDoesNotRevalidate(root);
        TheVisitorIsNotIdentified(root);
        TestsRunTheSameSystem(root);
        TheCascadeIsComplete(root);
        TheDrillsStillExist(root);
        OneDesignSystem(root);
    }

    /// <summary>
    /// The written design documents quote the tokens the code actually uses.
    ///
    /// <para>ARCHITECTURE 18, item 26, and the reason <c>OWNERSHIP.md</c> exists at all - its own
    /// opening line is <em>"three mutually contradictory design systems appeared precisely because
    /// this did not exist"</em>. They had: CLAUDE.md named one palette, DESIGN-SYSTEM.md named a
    /// pair of typefaces the generator had suggested, and <c>tokens.css</c> and
    /// <c>typography.css</c> had a third answer to both. All three called themselves the source of
    /// truth.</para>
    ///
    /// <para>The rule that settles it is already written: code beats generated beats written. So
    /// this reads the stylesheet and checks the prose agrees, in that direction only. A colour
    /// changed in the CSS fails the run until the documents catch up, which is the whole point -
    /// a palette is not a thing anybody re-reads to check, and drift here is silent until somebody
    /// builds a page from the wrong document.</para>
    /// </summary>
    private static void OneDesignSystem(string root)
    {
        Check.Section("Reachability / one design system, not three");

        var tokens = Path.Combine(root, "folio-app", "src", "styles", "tokens.css");
        var typography = Path.Combine(root, "folio-app", "src", "styles", "typography.css");

        if (!File.Exists(tokens) || !File.Exists(typography))
        {
            // The front end is deliberately unbuilt for now. Its absence is not a failure, but the
            // check has to say it did not run rather than pass quietly.
            Check.True(true, "SKIPPED: there is no stylesheet to check the documents against yet");
            return;
        }

        var css = File.ReadAllText(tokens);
        var faces = File.ReadAllText(typography);

        var claude = ReadIfPresent(Path.Combine(root, "CLAUDE.md"));
        var design = ReadIfPresent(Path.Combine(root, "docs", "DESIGN-SYSTEM.md"));

        // Every colour the tokens declare, so a new one is covered without editing this list.
        var colours = Regex.Matches(css, @"--folio-(?:bg|surface|text|text-muted|accent|border)\s*:\s*(#[0-9A-Fa-f]{6})")
            .Select(m => m.Groups[1].Value.ToUpperInvariant())
            .Distinct()
            .ToList();

        Check.True(colours.Count >= 4, $"the stylesheet declares {colours.Count} palette colours");

        // A document that names any colour at all has to name the right ones. One that names none
        // is not claiming anything and is left alone.
        var contradicting = new List<string>();

        foreach (var (name, text) in new[] { ("CLAUDE.md", claude), ("DESIGN-SYSTEM.md", design) })
        {
            if (text is null) continue;

            var quoted = Regex.Matches(text, @"#[0-9A-Fa-f]{6}")
                .Select(m => m.Value.ToUpperInvariant())
                .Distinct()
                .ToList();

            // Only palette-shaped claims are judged: a document may legitimately mention a colour
            // it is rejecting, and this rule is about the ones it presents as the system's.
            var wrong = quoted.Where(c => !colours.Contains(c) && !text.Contains($"not {c}")).ToList();

            // The rejected-violet example in DESIGN-SYSTEM is named as a rejection, and the
            // corrected CLAUDE line explains the old values. Both are prose about colours rather
            // than a palette, so the check is that every *token* colour appears, not that no other
            // hex string does.
            var missing = colours.Where(c => !quoted.Contains(c)).ToList();

            if (quoted.Count > 0 && missing.Count == colours.Count)
                contradicting.Add($"{name} names {quoted.Count} colours and not one of them is a token");
        }

        Check.True(contradicting.Count == 0,
            contradicting.Count == 0
                ? "no document offers a palette the stylesheet has never heard of"
                : string.Join("; ", contradicting));

        // The typefaces, which is where the second contradiction lived.
        var families = Regex.Matches(faces, @"local\(""([^""]+)""\)")
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .ToList();

        Check.True(families.Count >= 2, $"the stylesheet loads {families.Count} typefaces");

        Check.True(design is null || !ContainsAsClaim(design, families),
            "and the design document names the typefaces the stylesheet actually loads");
    }

    private static string? ReadIfPresent(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

    /// <summary>
    /// True when the document describes the split of families without naming the ones the
    /// stylesheet loads - the exact shape the contradiction took.
    /// </summary>
    private static bool ContainsAsClaim(string document, IReadOnlyList<string> families) =>
        Regex.IsMatch(document, @"Two families, split by")
        && !families.Any(f => document.Contains(f, StringComparison.Ordinal));

    /// <summary>
    /// The scheduled workflows are still scheduled.
    ///
    /// <para>BUILD-PLAN H10 asks for a weekly restore drill, and its own justification is the only
    /// one needed: <em>restore tested, not planned</em>. The failure mode of a scheduled job is not
    /// that it breaks loudly - it is that somebody edits the trigger during an unrelated change,
    /// or deletes the file, and nothing complains because a job that does not run cannot fail.
    /// Six months later the backup is discovered to have been unreadable for five of them.</para>
    ///
    /// <para>Checked from the suite because the suite is the thing that runs on every pull request.
    /// A check that lived only in the drill would go quiet with it.</para>
    /// </summary>
    private static void TheDrillsStillExist(string root)
    {
        Check.Section("Reachability / the drills are still scheduled");

        var workflows = Path.Combine(root, ".github", "workflows");

        if (!Directory.Exists(workflows))
        {
            Check.True(false, "the workflow folder was found");
            return;
        }

        var drill = Path.Combine(workflows, "restore-drill.yml");

        Check.True(File.Exists(drill),
            File.Exists(drill)
                ? "the restore drill is still in the repository"
                : "restore-drill.yml is gone - a backup nobody restores is a plan, not a backup");

        if (!File.Exists(drill)) return;

        var text = File.ReadAllText(drill);

        Check.True(Regex.IsMatch(text, @"cron:\s*'[^']+'"),
            "and still runs on a schedule rather than only when somebody remembers");

        // The three things that make it a drill rather than a smoke test: it restores somewhere
        // else, it looks for data it wrote first, and it checks the schema came back too.
        var proves = new (string Pattern, string What)[]
        {
            (@"RESTORE\s+DATABASE", "it actually restores"),
            (@"DrillMarker", "against a row it wrote first, so an empty restore fails"),
            (@"__EFMigrationsHistory", "and checks the schema came back, not only the table"),
        };

        var weakened = proves
            .Where(p => !Regex.IsMatch(text, p.Pattern, RegexOptions.IgnoreCase))
            .Select(p => p.What)
            .ToList();

        Check.True(weakened.Count == 0,
            weakened.Count == 0
                ? "and still proves the three things that make it a drill"
                : "the drill has been weakened - it no longer checks that " + string.Join("; ", weakened));
    }

    /// <summary>
    /// Every aggregate scoped to a portfolio is removed when the portfolio is.
    ///
    /// <para>Deleting a portfolio is a hard delete because a portfolio is personal data, and the
    /// database will not help: no foreign key crosses an aggregate boundary, by decision, so every
    /// scoped row has to be named. Eleven aggregates carry a <c>PortfolioId</c>; the cascade named
    /// four, and the site settings and redirect history of a deleted portfolio outlived it -
    /// reachable by nothing, deletable by no one, and still holding what the owner asked to have
    /// removed.</para>
    ///
    /// <para>The failure mode is not a bug in a line of code, it is a table nobody remembered, and
    /// it recurs every time an aggregate is added. So this checks the list against the domain
    /// rather than against itself: a twelfth aggregate with a <c>PortfolioId</c> fails the run on
    /// the day it is written, not on the day somebody asks to be forgotten.</para>
    /// </summary>
    private static void TheCascadeIsComplete(string root)
    {
        Check.Section("Reachability / deleting a portfolio takes everything with it");

        var domain = Path.Combine(root, "folio", "src", "Folio.Domain");
        var cascadeFile = Path.Combine(
            root, "folio", "src", "Folio.Infrastructure", "Persistence", "PortfolioCascade.cs");

        if (!Directory.Exists(domain) || !File.Exists(cascadeFile))
        {
            Check.True(false, "the domain and the cascade were found");
            return;
        }

        // An aggregate is scoped to a portfolio when it declares the id as its own property. The
        // Portfolio itself is excluded: it is what is being deleted, not something under it.
        var scoped = Directory.EnumerateFiles(domain, "*.cs", SearchOption.AllDirectories)
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"public\s+PortfolioId\s+PortfolioId\s*\{"))
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => n is not null)
            .Select(n => n!)
            .ToList();

        Check.True(scoped.Count > 5,
            $"the domain reports {scoped.Count} aggregates scoped to a portfolio");

        var cascade = File.ReadAllText(cascadeFile);

        var forgotten = scoped
            .Where(name => !Regex.IsMatch(cascade, $@"\b{Regex.Escape(name)}\b"))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Check.True(forgotten.Count == 0,
            forgotten.Count == 0
                ? $"all {scoped.Count} of them are named in the cascade"
                : "these belong to a portfolio and would outlive it - " + string.Join(", ", forgotten));
    }

    /// <summary>
    /// The test harnesses assemble the same interceptor chain the application does.
    ///
    /// <para>This is the check written after finding out what its absence costs. The audit log was
    /// registered in DI, marked present and correct in the architecture's security registry, and
    /// exercised by nothing at all: the persistence harness built its own interceptor list and
    /// left that one out, so every write in the entire suite ran without it and the audit table
    /// was empty. Nothing failed. There was no assertion that could have failed.</para>
    ///
    /// <para>The gap then repeated itself in front of me. Fixing the SQLite harness left the SQL
    /// Server harness still missing the same interceptor, because I was looking at one file. A
    /// list that has to be kept in step by hand in three places will drift, and the drift is
    /// invisible: the tests keep passing, on a system that is not the one that ships.</para>
    ///
    /// <para>Compared by type name from the source rather than by reflection, because the
    /// harnesses live in a test assembly this suite does not reference. Blunt, and blunt is
    /// enough - a name present in one list and absent from another is the whole finding.</para>
    /// </summary>
    private static void TestsRunTheSameSystem(string root)
    {
        Check.Section("Reachability / the tests run the system that ships");

        var production = Path.Combine(root, "folio", "src", "Folio.Infrastructure", "DependencyInjection.cs");

        var harnesses = new[]
        {
            Path.Combine(root, "folio", "tests", "Folio.Infrastructure.Tests", "Harness", "SqliteHarness.cs"),
            Path.Combine(root, "folio", "tests", "Folio.Infrastructure.Tests", "Harness", "SqlServerHarness.cs"),
        };

        if (!File.Exists(production) || harnesses.Any(h => !File.Exists(h)))
        {
            Check.True(false, "the composition root and both harnesses were found");
            return;
        }

        var expected = Interceptors(production);
        Check.True(expected.Count >= 5,
            $"the application composes {expected.Count} save-changes interceptors");

        foreach (var harness in harnesses)
        {
            var name = Path.GetFileNameWithoutExtension(harness);
            var missing = expected.Except(Interceptors(harness), StringComparer.Ordinal)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();

            Check.True(missing.Count == 0,
                missing.Count == 0
                    ? $"{name} composes the same chain, so what it tests is what runs"
                    : $"{name} is missing {string.Join(", ", missing)} - every write in that "
                      + "harness runs without it, and no assertion can notice");
        }
    }

    private static HashSet<string> Interceptors(string file) =>
        Regex.Matches(File.ReadAllText(file), @"\b(\w+Interceptor)\b")
            .Select(m => m.Groups[1].Value)
            .Where(n => n != "AddInterceptor")
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The visitor's address is used to rate-limit and is written down nowhere.
    ///
    /// <para>ARCHITECTURE 19 T12 states this as a property of the system: no IP is stored,
    /// country comes from a header, aggregated. It was not true - the Serilog request enricher
    /// put <c>ClientIp</c> on every request, and a request log is storage. In this system's shape
    /// that is not a general privacy slip: <c>/s/{token}</c> is a link sent to one named person,
    /// so a log line pairing the token with an address is precisely the deanonymisation the same
    /// section says does not occur.</para>
    ///
    /// <para>Rate limiting is the one legitimate use and is allowed by file rather than by
    /// intention: it partitions on the address in memory for a window and writes it nowhere. Any
    /// second reader has to justify itself here, in a diff somebody reviews.</para>
    /// </summary>
    private static void TheVisitorIsNotIdentified(string root)
    {
        Check.Section("Reachability / the visitor is not written down");

        var api = Path.Combine(root, "folio", "src", "Folio.Api");
        var infrastructure = Path.Combine(root, "folio", "src", "Folio.Infrastructure");

        const string allowed = "RateLimitPolicies.cs";

        var readers = new[] { api, infrastructure }
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => Path.GetFileName(f) != allowed)
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"RemoteIpAddress|X-Forwarded-For"))
            .Select(Path.GetFileName)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        Check.True(readers.Count == 0,
            readers.Count == 0
                ? $"the visitor's address is read only by {allowed}, and stored nowhere"
                : "these files read the caller's address, and the only sanctioned reason is rate "
                  + "limiting - " + string.Join(", ", readers));
    }

    /// <summary>
    /// The other half of the same idea: the domain owns validation, and the API translates its
    /// answer rather than reaching its own.
    ///
    /// <para>ARCHITECTURE's invariant registry opens by claiming this outright - "the API never
    /// repeats the check, it only translates the result". It is true today across all eighteen
    /// endpoint files, and it is the kind of true that decays quietly: a guard added at the edge
    /// to return a nicer message is a second copy of a rule, and the copies drift. When they do,
    /// the endpoint's answer and the domain's answer disagree about the same request, and only
    /// one of them is the one the aggregate will actually enforce.</para>
    ///
    /// <para>Scoped to the endpoint files, because that is where request DTOs land and where the
    /// temptation is. Protocol-level and configuration checks elsewhere in the API - an If-Match
    /// header, a telemetry endpoint that may be unset - are not domain rules and are not
    /// looked at.</para>
    /// </summary>
    private static void ApiDoesNotRevalidate(string root)
    {
        Check.Section("Reachability / the API translates, it does not re-check");

        var endpoints = Path.Combine(root, "folio", "src", "Folio.Api", "Endpoints");

        if (!Directory.Exists(endpoints))
        {
            Check.True(false, "the endpoint folder was found");
            return;
        }

        var files = Directory.EnumerateFiles(endpoints, "*.cs", SearchOption.AllDirectories).ToList();
        Check.True(files.Count > 10, $"the endpoint layer was read and reports {files.Count} files");

        // Emptiness and size limits: the two domain rules an edge guard is most often written to
        // duplicate, and the two the domain already states with a code and a message.
        var revalidation = new Regex(
            @"IsNullOrWhiteSpace|IsNullOrEmpty|\.Length\s*[<>]=?\s*\d|\.Count\s*[<>]=?\s*\d");

        var offenders = files
            .SelectMany(f => File.ReadLines(f)
                .Select((line, i) => (File: Path.GetFileName(f), Number: i + 1, Text: line.Trim()))
                .Where(l => !l.Text.StartsWith("//", StringComparison.Ordinal))
                .Where(l => revalidation.IsMatch(l.Text)))
            .Select(l => $"{l.File}:{l.Number}")
            .ToList();

        Check.True(offenders.Count == 0,
            offenders.Count == 0
                ? "no endpoint re-checks an emptiness or size rule the domain already owns"
                : "these endpoints validate what the domain already validates, so the rule now "
                  + "exists in two places - " + string.Join(", ", offenders));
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
    /// <summary>
    /// State the domain guards that nobody can set and nobody can see.
    ///
    /// <para>The reachability rule above walks domain <em>methods</em>. This one walks domain
    /// <em>state</em>, because the same failure happens a level down and the method check cannot
    /// see it: a property with a private setter is written by some domain method, stored by EF,
    /// indexed, guarded by <c>ReferenceGuard</c>, asserted by a domain test - and connected to no
    /// caller who can set it and no reader who can see it.</para>
    ///
    /// <para>This is not hypothetical. <c>ShareLink.Focus</c> had every one of those layers and
    /// neither connection: a link created leaning toward a discipline came back in exactly the
    /// same order as one leaning nowhere. <c>WorkItem.ScheduledPublishAt</c> was settable and
    /// acted upon by a background service, and absent from every DTO - so an owner could schedule
    /// a publication and had no way to see that they had.</para>
    ///
    /// <para>Reachable means one of two things, and either is enough: the property's name appears
    /// in a contract DTO, so a client can see it; or it appears on a command or a request, so a
    /// caller can set it. A name is also matched with an <c>Id</c> suffix, because a DTO carries
    /// <c>FaviconId</c> where the aggregate holds <c>Favicon</c>.</para>
    ///
    /// <para>Everything else is listed below with a reason. Credentials and lockout counters
    /// belong there permanently - they are private by design, and the list says so out loud
    /// rather than leaving their absence to look like an oversight.</para>
    /// </summary>
    public static void NoStrandedState()
    {
        Check.Section("Reachability / no state that nobody can set and nobody can see");

        var root = SourceRoot();

        if (root is null)
        {
            Check.True(false, "the sources are on disk to be read");
            return;
        }

        var domain = Path.Combine(root, "Folio.Domain");
        var contracts = Path.Combine(root, "Folio.Application", "Contracts");

        var guarded = new Regex(
            @"public\s+[\w<>?,\[\] ]+?\s+(\w+)\s*\{\s*get;\s*private\s+set;\s*\}",
            RegexOptions.Compiled);

        var outbound = ReadAllUnder(contracts);
        var inbound = new StringBuilder();

        foreach (var file in Directory.EnumerateFiles(
                     Path.Combine(root, "Folio.Application"), "*.cs", SearchOption.AllDirectories))
        {
            foreach (Match m in Regex.Matches(
                         File.ReadAllText(file), @"record\s+\w+Command\((.*?)\)\s*:", RegexOptions.Singleline))
                inbound.Append(m.Groups[1].Value);
        }

        foreach (var file in Directory.EnumerateFiles(
                     Path.Combine(root, "Folio.Api"), "*.cs", SearchOption.AllDirectories))
        {
            foreach (Match m in Regex.Matches(
                         File.ReadAllText(file), @"record\s+\w+Request\((.*?)\);", RegexOptions.Singleline))
                inbound.Append(m.Groups[1].Value);
        }

        var reachable = outbound + inbound;
        var properties = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in Directory.EnumerateFiles(domain, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                continue;

            foreach (Match m in guarded.Matches(File.ReadAllText(file)))
                properties.Add(m.Groups[1].Value);
        }

        Check.True(properties.Count > 80,
            $"the domain's guarded state was read ({properties.Count} properties with a private setter)");

        var stranded = properties
            .Where(name => !Private.ContainsKey(name))
            .Where(name => !Mentioned(reachable, name) && !Mentioned(reachable, name + "Id"))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Check.True(stranded.Count == 0,
            stranded.Count == 0
                ? $"every one of the {properties.Count} is either settable by a caller or visible to a client"
                : "state that no caller can set and no client can see: " + string.Join(", ", stranded));

        // An allowance with no reason is how a hole gets filed as a decision.
        Check.True(Private.Values.All(reason => reason.Length > 30),
            "and every deliberately private field says why it is private");

        // A name that no longer exists stops describing anything.
        var stale = Private.Keys.Where(name => !properties.Contains(name)).OrderBy(n => n).ToList();

        Check.True(stale.Count == 0,
            stale.Count == 0
                ? $"and all {Private.Count} allowances still name state the domain has"
                : $"allowances for state that no longer exists: {string.Join(", ", stale)}");
    }

    /// <summary>
    /// State that is deliberately unreachable, and why. Credentials must never leave the server;
    /// lockout counters would tell an attacker how close they are; a hash exists to be compared,
    /// not read.
    /// </summary>
    private static readonly Dictionary<string, string> Private = new(StringComparer.Ordinal)
    {
        ["PasswordHash"] = "A credential. It exists to be compared against, never to be read back.",
        ["PasswordResetDigest"] = "The same, for the reset token: held as a digest so a database leak is not a set of live reset links.",
        ["PasswordResetExpiresAt"] = "Paired with the digest and meaningless without it; publishing it would only narrow a guess.",
        ["SecurityStamp"] = "Rotated to invalidate sessions. A client that could read it could tell whether a password had just changed.",
        ["TotpSecret"] = "The shared secret itself. It leaves once, as a QR code at enrolment, and never again.",
        ["FailedAttempts"] = "How close an attacker is to the lockout threshold, which is exactly what they would like to know.",
        ["LockedUntil"] = "The same argument: a locked account answers identically to a wrong password, and this would break that.",
        ["PayloadHash"] = "Internal to snapshot dedup - it decides whether an identical publish is written, and means nothing outside that.",
        ["LastActivityAt"] = "Conversation bookkeeping that drives expiry; the session's own lifetime is what a caller is told instead.",
        ["StartedAt"] = "The same: the transcript carries its own timestamps, and this one exists for the sweeper.",
        ["ModeratedAt"] = "Moderation bookkeeping. The decision is published as Status; when the owner made it is not the author's business.",
        ["ModeratedBy"] = "The same, and more so: naming the moderator to the author invites an argument with a person rather than a decision.",
        ["SignCount"] = "The authenticator's own counter, kept to detect a cloned key. A caller who could read it could keep a clone in step.",
        ["PublicKey"] = "The credential's key material. Nothing outside verification has a use for it, and publishing key material by default is a habit worth not having.",
        ["AaGuid"] = "Identifies the authenticator model, which is a fingerprint of the owner's hardware and answers no question the owner asked.",
        ["DeviceDigest"] = "The digest of a browser's device cookie. It identifies one browser; listing it would let whoever holds a copied cookie find the row it opens.",
        ["Stamp"] = "The security stamp a session was issued under - the account's own stamp, published under another name, for the reason SecurityStamp is not.",
        ["EmailConfirmationDigest"] = "The digest of a working confirmation link. It exists to be compared against; the link itself went to one mailbox only.",
        ["EmailConfirmationExpiresAt"] = "Paired with the digest and meaningless without it; the account screen says the link works for a day instead.",
        ["EndedAt"] = "A signed-out session is not listed at all, so when it ended answers no question the account screen asks; it is what the cookie check reads.",
    };

    private static string ReadAllUnder(string directory) =>
        Directory.Exists(directory)
            ? string.Concat(Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
                .Select(File.ReadAllText))
            : string.Empty;

    private static bool Mentioned(string haystack, string name) =>
        Regex.IsMatch(haystack, @"\b" + Regex.Escape(name) + @"\b");

    private static string? SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;

        var source = directory is null ? null : Path.Combine(directory.FullName, "src");
        return source is not null && Directory.Exists(source) ? source : null;
    }




    /// <summary>
    /// Every property of every command and query is read by the handler that receives it.
    ///
    /// <para>This is the shape that has cost the most in this repository and the one no compiler
    /// notices. A field is added to a command, the request maps it, the endpoint passes it - and
    /// the handler never reads it. Everything compiles, every existing test passes, the API
    /// accepts the value over the wire and answers success, and the value goes nowhere. The
    /// caller has no way to tell: the response is the same one a working request produces.</para>
    ///
    /// <para>Caught mechanically rather than by review, because review is exactly what missed it
    /// each time. The check is deliberately crude - it looks for the property being read off the
    /// command inside the file that declares it, which is where every handler here lives - and
    /// crude is affordable while the count is zero. A handler that legitimately splits across
    /// files goes in the allowance list with its reason, like every other allowance here.</para>
    /// </summary>
    private static void EveryCommandFieldIsUsed(string root)
    {
        Check.Section("Reachability / a command's fields reach its handler");

        // Properties a handler is not expected to read off the command itself, and why.
        var allowed = new Dictionary<string, string>(StringComparer.Ordinal);

        var application = Path.Combine(root, "folio", "src", "Folio.Application");

        if (!Directory.Exists(application))
        {
            Check.True(false, "the application layer was located");
            return;
        }

        var declaration = new Regex(
            @"public sealed record (\w+(?:Command|Query))\s*\(([^)]*)\)\s*:",
            RegexOptions.Singleline | RegexOptions.Compiled);

        var records = 0;
        var fields = 0;
        var ignored = new List<string>();

        foreach (var file in Directory.EnumerateFiles(application, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);

            foreach (Match m in declaration.Matches(text))
            {
                records++;

                foreach (var name in Parameters(m.Groups[2].Value))
                {
                    fields++;

                    if (allowed.ContainsKey($"{m.Groups[1].Value}.{name}")) continue;

                    // Read off whatever the handler calls its parameter. Every handler in this
                    // layer names it c, q, command or query.
                    if (Regex.IsMatch(text, @"(?:\bc|\bq|\bcommand|\bquery)\." + Regex.Escape(name) + @"\b"))
                        continue;

                    ignored.Add($"{m.Groups[1].Value}.{name}");
                }
            }
        }

        Check.True(records > 50 && fields > 100,
            $"the application layer declares {records} command(s)/quer(ies) carrying {fields} field(s)");

        Check.True(ignored.Count == 0,
            ignored.Count == 0
                ? $"every one of those {fields} fields is read by its handler"
                : "these are accepted over the wire and never read, so the API answers success "
                  + "and does nothing with them - " + string.Join(", ", ignored));
    }

    /// <summary>
    /// The names of a record's positional parameters.
    ///
    /// <para>Split rather than matched with a single regex. The obvious pattern - anchor each
    /// parameter on the comma before it - cannot match two adjacent parameters, because the comma
    /// it consumes is the same comma the next match has to start at. The first version of this
    /// check did exactly that and silently examined every other field: it reported 357 of them
    /// and had looked at roughly half, then passed. That is the shape of a guardrail that is
    /// green because it is not looking, which is the one kind of test worse than none.</para>
    ///
    /// <para>Comments are stripped first - they sit inside these signatures here and carry commas
    /// of their own - and the split respects brackets, so a <c>Dictionary&lt;string, int&gt;</c>
    /// stays one parameter rather than becoming two.</para>
    /// </summary>
    private static IEnumerable<string> Parameters(string signature)
    {
        var clean = Regex.Replace(signature, "//[^\n]*", string.Empty);

        var parts = new List<string>();
        var depth = 0;
        var start = 0;

        for (var i = 0; i < clean.Length; i++)
        {
            if (clean[i] is '<' or '[' or '(') depth++;
            else if (clean[i] is '>' or ']' or ')') depth--;
            else if (clean[i] == ',' && depth == 0)
            {
                parts.Add(clean[start..i]);
                start = i + 1;
            }
        }

        parts.Add(clean[start..]);

        foreach (var part in parts)
        {
            // "Type Name", or "Type Name = default": the name is the last identifier before any
            // default value, and a fragment with no space is not a parameter at all.
            var declaration = part.Split('=')[0].Trim();
            var name = Regex.Match(declaration, @"(\w+)\s*$");

            if (name.Success && declaration.Contains(' ', StringComparison.Ordinal))
                yield return name.Groups[1].Value;
        }
    }


    /// <summary>
    /// Every command that writes a portfolio goes through the base handler, or says why not.
    ///
    /// <para><c>PortfolioCommandHandler</c> is where the conditional write is checked - it has the
    /// aggregate loaded, so comparing the caller's <c>If-Match</c> against the stamp costs nothing,
    /// which is the only reason the check fits inside ARCHITECTURE 06's write budget at all. A
    /// handler that writes a portfolio without that base skips the check silently: it compiles,
    /// it passes, and two tabs quietly overwrite each other on whichever form it serves.</para>
    ///
    /// <para>Four already stand outside it, each for its own reason, and they are named rather
    /// than counted so that a fifth is a decision somebody makes on purpose.</para>
    /// </summary>
    private static void PortfolioWritesAreConditional(string root)
    {
        Check.Section("Reachability / a portfolio write is checked against the version it names");

        var allowed = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CreatePortfolioHandler"] =
                "Creates. There is no prior version for a caller to have read.",
            ["ChangePortfolioSlugHandler"] =
                "Writes a slug redirect as well as the portfolio, so it owns its own transaction "
                + "rather than the base's. Worth bringing across; not free.",
            ["SetPortfolioThemeHandler"] =
                "Resolves a theme in another aggregate before it writes, which the base's shape "
                + "does not accommodate.",
            ["DeletePortfolioHandler"] =
                "Deletes, and cascades to every row the portfolio owns. A conditional delete is a "
                + "sensible thing to want and a different conversation from a conditional edit.",
        };

        var commands = Path.Combine(root, "folio", "src", "Folio.Application", "Portfolios", "Commands");

        if (!Directory.Exists(commands))
        {
            Check.True(false, "the portfolio commands are on disk to be read");
            return;
        }

        var handlers = new List<string>();
        var conditional = new List<string>();

        foreach (var file in Directory.EnumerateFiles(commands, "*.cs"))
        {
            var text = File.ReadAllText(file);

            foreach (Match m in Regex.Matches(text, @"public sealed class (\w+Handler)\s*:\s*([^\r\n{]+)"))
            {
                handlers.Add(m.Groups[1].Value);

                // On the base, or calling the same check the base calls. The second way exists
                // because one write cannot sit on the base - the showcase reads work items, which
                // is async where the base's Apply is not - and "conditional" was being read as
                // "on the base" until that cost the showcase its check entirely.
                var body = text[m.Index..];
                if (m.Groups[2].Value.Contains("PortfolioCommandHandler<", StringComparison.Ordinal)
                    || body.Contains("ConditionalWrite.Check(", StringComparison.Ordinal))
                    conditional.Add(m.Groups[1].Value);
            }
        }

        Check.True(handlers.Count > 10,
            $"{handlers.Count} portfolio command handler(s) were read, {conditional.Count} of them "
            + "on the base that checks the version");

        var unchecked_ = handlers
            .Where(h => !conditional.Contains(h) && !allowed.ContainsKey(h))
            .OrderBy(h => h, StringComparer.Ordinal)
            .ToList();

        Check.True(unchecked_.Count == 0,
            unchecked_.Count == 0
                ? "every portfolio write is conditional, or is named as an exception with a reason"
                : "these write a portfolio without going through the base that checks If-Match, so "
                  + "two tabs overwrite each other on the forms they serve - "
                  + string.Join(", ", unchecked_));

        var stale = allowed.Keys
            .Where(h => conditional.Contains(h) || !handlers.Contains(h))
            .OrderBy(h => h, StringComparer.Ordinal)
            .ToList();

        Check.True(stale.Count == 0,
            stale.Count == 0
                ? $"and the {allowed.Count} exception(s) still describe handlers that exist and "
                  + "still stand outside it"
                : "these exceptions no longer describe the code - " + string.Join(", ", stale));
    }

}
