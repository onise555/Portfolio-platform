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
            .Count(r => !r.Equals(string.Empty, StringComparison.Ordinal)
                        && !r.StartsWith("health", StringComparison.OrdinalIgnoreCase)
                        && !r.StartsWith("swagger", StringComparison.OrdinalIgnoreCase));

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

        // Error codes are the API's most public contract - a client branches on them - and they
        // were the one documented number nothing watched. CLAUDE.md said 185; the real figure had
        // reached 361 without a single run noticing. Counted from source rather than by reflection
        // because almost all of them are constructed inside the method that fails, not declared
        // as fields: `new Error("work.facet_duplicate", ...)` is syntax, not a symbol.
        var errorCodes = DistinctErrorCodes(Path.Combine(root, "folio", "src"));

        Check.True(errorCodes.Count > 0, $"error codes were read from source ({errorCodes.Count} distinct)");

        var malformed = errorCodes
            .Where(c => !Regex.IsMatch(c, @"^[a-z][a-z0-9_]*\.[a-z][a-z0-9_]*$"))
            .ToList();

        Check.True(malformed.Count == 0,
            malformed.Count == 0
                ? "every error code is a lower case dotted pair, which is what makes it branchable"
                : $"these error codes are not a lower case dotted pair - {string.Join(", ", malformed)}");

        // ARCHITECTURE 11 publishes the codes as a contract, and a published contract that has
        // drifted from the code is worse than no contract: a client writes a branch for a code the
        // server no longer sends, or misses one it does. The catalogue is generated, so the only
        // thing worth asserting is that it was regenerated.
        var published = Folio.Application.Common.ErrorCatalogue.All
            .Select(e => e.Code)
            .ToHashSet(StringComparer.Ordinal);

        var unpublished = errorCodes.Except(published, StringComparer.Ordinal).OrderBy(c => c).ToList();
        var invented = published.Except(errorCodes, StringComparer.Ordinal).OrderBy(c => c).ToList();

        Check.True(unpublished.Count == 0,
            unpublished.Count == 0
                ? $"every one of the {errorCodes.Count} error codes in source is published at /api/v1/errors"
                : "these codes exist in source and are not published - a client cannot write a "
                  + $"branch for them: {string.Join(", ", unpublished.Take(12))}"
                  + (unpublished.Count > 12 ? $" (+{unpublished.Count - 12} more)" : string.Empty));

        Check.True(invented.Count == 0,
            invented.Count == 0
                ? "and the catalogue invents none - every published code is one the system can send"
                : "these codes are published but no longer exist in source: "
                  + string.Join(", ", invented.Take(12)));

        // The messages are the other half of "meaning". An entry with no message publishes a code
        // and says nothing about it, which is the state the generator exists to avoid.
        var silent = Folio.Application.Common.ErrorCatalogue.All
            .Where(e => string.IsNullOrWhiteSpace(e.Message))
            .Select(e => e.Code)
            .ToList();

        Check.True(silent.Count == 0,
            silent.Count == 0
                ? "and every entry carries the message the system sends with it"
                : $"published with no meaning: {string.Join(", ", silent.Take(12))}");

        // The project count, because two documents disagreed about it in words rather than digits
        // - CLAUDE.md said twelve and README said nine - and a count spelled out is a count no
        // regex was watching. Read from disk rather than from a list: adding a project should not
        // require remembering to edit prose.
        var projects = Directory.EnumerateFiles(Path.Combine(root, "folio"), "*.csproj",
            SearchOption.AllDirectories).Count();

        var readme = ReadOrEmpty(Path.Combine(root, "folio", "README.md"));
        var spelled = new[] { "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight",
            "Nine", "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen" };

        var claimed = spelled
            .Select((word, n) => (word, n))
            .Where(x => x.n > 0 && readme.Contains(x.word + " projects", StringComparison.OrdinalIgnoreCase))
            .Select(x => x.n)
            .ToList();

        Check.True(claimed.Count == 1 && claimed[0] == projects,
            claimed.Count == 1 && claimed[0] == projects
                ? $"README counts the projects correctly ({projects})"
                : $"README states {(claimed.Count == 1 ? claimed[0].ToString() : "no")} projects "
                  + $"but the solution has {projects}");

        Compare(claude, @"(\d+)\s+stable error codes", errorCodes.Count, "error codes", "CLAUDE.md");
        Compare(map, @"(\d+)\s+stable error codes", errorCodes.Count, "error codes", "BACKEND-MAP");

        Compare(map, @"(\d+)\s+endpoints", routes, "endpoints", "BACKEND-MAP");
        Compare(map, @"(\d+)\s+use cases", useCases, "use cases", "BACKEND-MAP");
        Compare(map, @"(\d+)\s+enums", enums, "enums", "BACKEND-MAP");
        Compare(map, @"(\d+)\s+domain types", domainTypes, "domain types", "BACKEND-MAP");
        Compare(claude, @"(\d+)\s+Minimal API endpoints", routes, "endpoints", "CLAUDE.md");
        Compare(claude, @"(\d+)\s+types", domainTypes, "domain types", "CLAUDE.md");
        Compare(claude, @"(\d+)\s+enums", enums, "enums", "CLAUDE.md");
        Compare(claude, @"(\d+)\s+use cases", useCases, "use cases", "CLAUDE.md");

        // BUILD-PLAN C44: every restatement, not the first. BACKEND-MAP opens with the figures
        // and then repeats "N use cases" and "N endpoints" at the head of its own sections, and
        // CLAUDE.md names the plan's size and the owner surface; a figure that is right once and
        // stale twice is stale.
        CompareAll(map, @"(\d+)\s+endpoints", routes, "endpoints", "BACKEND-MAP");
        CompareAll(map, @"(\d+)\s+use cases", useCases, "use cases", "BACKEND-MAP");
        CompareAll(claude, @"(\d+)\s+use cases", useCases, "use cases", "CLAUDE.md");

        var planTasks = Regex.Count(ReadOrEmpty(Path.Combine(root, "docs", "BUILD-PLAN.html")), @"^\s*\[""[A-Z]\d+"",", RegexOptions.Multiline);
        Check.True(planTasks > 80, $"BUILD-PLAN.html was read ({planTasks} tasks)");
        Compare(claude, @"BUILD-PLAN\.html`\s*\((\d+)\s+tasks", planTasks, "plan tasks", "CLAUDE.md");

        var ownerRoutes = app.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Count(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>() is not null);
        Compare(claude, @"(\d+)\s+owner routes", ownerRoutes, "owner routes", "CLAUDE.md");

        // Written as a word in the documents, and about to become sixteen, so the count is
        // reported rather than matched — parsing English is not what this rule is for.
        Check.True(aggregates == 24, $"the domain reports {aggregates} aggregate roots (documents say twenty-four)");

        // Suite totals belong to the runner, which recomputes them, and not to prose, which
        // does not. Asserting their absence is what keeps ADR-14's "link, do not restate"
        // from being a convention that only holds while someone remembers it.
        // Every authored document, not just the two this rule started with. ARCHITECTURE 15 and
        // QUALITY.md were outside it and went stale exactly as predicted: 15 still said "494
        // შემოწმება" and carried a pyramid whose rows read "missing", "blocked by the harness" and
        // "SQLite only" for things that have since been built. A rule that watches two of five
        // documents is a rule that teaches you the other three are fine.
        var authored = new (string Name, string Text)[]
        {
            ("BACKEND-MAP.md", map),
            ("CLAUDE.md", claude),
            ("QUALITY.md", ReadOrEmpty(Path.Combine(root, "docs", "QUALITY.md"))),
            ("ARCHITECTURE.html", ReadOrEmpty(Path.Combine(root, "docs", "ARCHITECTURE.html"))),
            ("SPEC-AUDIT.md", ReadOrEmpty(Path.Combine(root, "docs", "SPEC-AUDIT.md"))),
        };

        // SPEC-AUDIT is a dated record of what each pass found, so a number inside it is history
        // rather than a claim about today. It is read for the LocalizedText check below and
        // deliberately exempt from this one.
        var totals = authored
            .Where(d => d.Name != "SPEC-AUDIT.md")
            .Select(d => (d.Name, Match: Regex.Match(d.Text, @"\d+\s+(checks|შემოწმებ)")))
            .Where(d => d.Match.Success)
            .ToList();

        Check.True(totals.Count == 0,
            totals.Count == 0
                ? $"none of the {authored.Length - 1} authored documents restates a suite total that "
                  + "docs/VERIFICATION.md owns"
                : "a document restates a suite total that docs/VERIFICATION.md owns: "
                  + string.Join(", ", totals.Select(t => $"{t.Name} says \"{t.Match.Value}\"")));

        // The claim that started this rule. It is asserted by absence, which is the only way
        // to state "this does not exist" as a test.
        Check.True(domain.GetTypes().All(t => t.Name != "LocalizedText")
                   && !map.Contains("LocalizedText primitive exists", StringComparison.Ordinal)
                   && !claude.Contains("`LocalizedText` exists", StringComparison.Ordinal),
            "no document claims a LocalizedText primitive while the domain has none");
    }

    /// <summary>
    /// Every distinct code the system can return. Both shapes are counted: the inline
    /// <c>new Error("code", ...)</c> that domain rules use, and the target-typed
    /// <c>= new("code", ...)</c> that the central ApplicationErrors table uses.
    /// </summary>
    private static IReadOnlyCollection<string> DistinctErrorCodes(string sourceRoot)
    {
        if (!Directory.Exists(sourceRoot)) return Array.Empty<string>();

        var inline = new Regex(@"new Error\(\s*""([^""]+)""");

        // `Error Something = new("code", ...)`, with the type named on the left. Target-typed new
        // is the ordinary way to write one of these, and this pattern used to be applied to
        // ApplicationErrors.cs alone - on the reasoning that elsewhere `= new("...")` builds slugs
        // and ids rather than errors. That is true, and naming the type settles it without the
        // file name having to.
        //
        // What the narrower version cost: an error declared as a field on a handler was invisible
        // here, so it was neither checked against the published catalogue nor reported as missing
        // from it. It passed by being absent from both sides at once - and
        // auth.invalid_credentials, the answer to every failed sign-in and the most frequently
        // returned code in the system, was not published at all. Saying so is this check's whole
        // job.
        var declared = new Regex(@"\bError\s+\w+\s*=\s*new\(\s*""([^""]+)""");

        // And the codes handed to something that builds the error for them: a parser of an enum or
        // an id list (`Mapping.ToEnum<T>(value, "media.kind")`), a local `Fail("filter.too_many", ...)`
        // and `ApplicationErrors.InUse("tag.in_use", ...)`. Eighty-eight codes reached a client this
        // way - every enum a request names, every in-use refusal - and none was published, because
        // only the two shapes above were read.
        const string Code = @"""([a-z][a-z0-9_]*\.[a-z][a-z0-9_]*)""";
        var handed = new[]
        {
            new Regex(@"\b(?:ToEnum|ToOptionalEnum|Enums)<[\w.]+>\([^;]*?,\s*" + Code + @"\s*\)"),
            new Regex(@"\bGuids\([^;]*?,\s*" + Code + @"\s*\)"),
            new Regex(@"\bFail\(\s*" + Code + @"\s*,"),
            new Regex(@"\bInUse\(\s*" + Code + @"\s*,"),
        };

        var codes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.EndsWith("ErrorCatalogue.cs", StringComparison.Ordinal))
                continue;

            var text = File.ReadAllText(file);

            foreach (Match m in inline.Matches(text)) codes.Add(m.Groups[1].Value);
            foreach (Match m in declared.Matches(text)) codes.Add(m.Groups[1].Value);
            foreach (var pattern in handed)
                foreach (Match m in pattern.Matches(text)) codes.Add(m.Groups[1].Value);
        }

        return codes;
    }

    /// <summary>Every place a document states the figure, not only the first; a second mention is a second claim.</summary>
    private static void CompareAll(string document, string pattern, int actual, string subject, string where)
    {
        var stated = Regex.Matches(document, pattern, RegexOptions.IgnoreCase)
            .Select(m => int.Parse(m.Groups[1].Value))
            .ToList();
        var wrong = stated.Where(n => n != actual).ToList();

        Check.True(stated.Count > 0 && wrong.Count == 0,
            stated.Count == 0
                ? $"{where} states a count of {subject}"
                : wrong.Count == 0
                    ? $"{where} states {subject} {stated.Count} time(s), every one {actual}"
                    : $"{where} restates {subject} as {string.Join(", ", wrong)} where the system reports {actual}");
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

    /// <summary>
    /// The scratch request file describes routes that exist.
    ///
    /// <para>ARCHITECTURE 18 §33. Every one of its twenty-five requests sent an
    /// <c>X-Folio-Actor</c> header on a path under <c>/api/</c>. The header was removed when real
    /// authentication arrived and the routes moved under <c>/api/v1/</c>; the file was not
    /// touched, so all of it answered 404 - and the first person to find out would have been
    /// somebody trying to learn the API from it.</para>
    ///
    /// <para>The same argument as every other rule here: it is a document making a claim about the
    /// system, so the system is asked whether the claim is true. Bodies are not checked - a
    /// request shape is the contract's job, and the OpenAPI snapshot already holds it - but a path
    /// either exists or it does not, and that is worth a second of every run.</para>
    /// </summary>
    public static void ScratchRequestsStillResolve(FolioAppFactory app)
    {
        Check.Section("Documentation / the .http walkthrough points at real routes");

        var root = RepositoryRoot();
        if (root is null)
        {
            Check.True(false, "the repository root was found");
            return;
        }

        var file = Path.Combine(root, "folio", "src", "Folio.Api", "Folio.Api.http");
        var text = ReadOrEmpty(file);

        Check.True(text.Length > 0, "Folio.Api.http was read from disk");
        if (text.Length == 0) return;

        var patterns = app.Services
            .GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()
            .Select(e => "/" + (e.RoutePattern.RawText ?? string.Empty).Trim('/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // A request line: a verb, a space, the host variable, then the path this rule cares about.
        var requests = Regex.Matches(text, @"^(GET|POST|PUT|PATCH|DELETE) \{\{host\}\}(\S+)",
            RegexOptions.Multiline);

        Check.True(requests.Count > 20,
            $"the file describes a walkthrough worth checking ({requests.Count} requests)");

        var missing = new List<string>();

        foreach (Match request in requests)
        {
            var path = request.Groups[2].Value.Split('?')[0].TrimEnd('/');

            // Substitute every {{variable}} with the route pattern's own placeholder shape, so a
            // filled-in id matches the {id:guid} it stands for.
            var candidate = Regex.Replace(path, @"\{\{[^}]+\}\}", "*");

            if (!patterns.Any(p => Matches(p, candidate)))
                missing.Add($"{request.Groups[1].Value} {path}");
        }

        Check.True(missing.Count == 0,
            missing.Count == 0
                ? $"all {requests.Count} of them resolve against the live route table"
                : "requests aimed at routes that do not exist: " + string.Join(", ", missing));
    }

    /// <summary>
    /// A route pattern and a concrete path, compared segment by segment. A <c>{...}</c> segment in
    /// the pattern accepts anything, and so does a <c>*</c> left behind by a substituted variable -
    /// the walkthrough's literal slugs ("onise", "ledger") are then compared as themselves, which
    /// is what makes this stricter than a prefix match.
    /// </summary>
    private static bool Matches(string pattern, string path)
    {
        var left = pattern.Trim('/').Split('/');
        var right = path.Trim('/').Split('/');

        if (left.Length != right.Length) return false;

        return !left.Where((segment, i) =>
            !segment.StartsWith('{')
            && right[i] != "*"
            && !string.Equals(segment, right[i], StringComparison.OrdinalIgnoreCase)).Any();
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

    /// <summary>
    /// The design document's palette is the palette the browser renders.
    ///
    /// <para>It was not, twice. DESIGN-SYSTEM.md described a cool grey - #FAFAFA, #09090B, an
    /// accent of #B4381F - under token names the stylesheet never had, while tokens.css rendered
    /// warm paper and burnt sienna. Two designs, and a document that could never have matched the
    /// code because it did not even share its vocabulary. The same document had already caught
    /// itself once on the typefaces and written the rule down: the code is what a browser renders,
    /// so it is what the document describes. This is that rule, run.</para>
    ///
    /// <para>The light column is read from the <c>:root</c> block, the dark column from the block
    /// the switch sets - <c>:root[data-theme="dark"]</c>, since the site went light unless asked -
    /// or from a <c>prefers-color-scheme: dark</c> block where a stylesheet still has one. Each
    /// value in the document's table has to be the value the stylesheet declares for that token.
    /// A design decision that changes the colour changes both in one commit, or fails here.</para>
    /// </summary>
    public static void DesignDocumentMatchesTheTokens()
    {
        Check.Section("Documentation / the design document's palette is the one the browser renders");

        var root = RepositoryRoot();
        if (root is null)
        {
            Check.True(false, "the repository root was located");
            return;
        }

        var tokensPath = Path.Combine(root, "folio-app", "src", "styles", "tokens.css");
        var designPath = Path.Combine(root, "docs", "FRONTEND-DESIGN.md");

        if (!File.Exists(tokensPath) || !File.Exists(designPath))
        {
            Check.True(false, "tokens.css and FRONTEND-DESIGN.md are both on disk to be compared");
            return;
        }

        var css = File.ReadAllText(tokensPath);
        var doc = File.ReadAllText(designPath);

        // One block at a time: the stylesheet declares the same token in :root, in the dark
        // block and in the dark band, and reading the whole file as one dictionary threw on the
        // second declaration. A block is the text between the selector's braces; the last
        // declaration of a token inside it wins, as it does in the browser.
        static Dictionary<string, string> Declared(string block)
        {
            var declared = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(block, @"(--folio-[a-z0-9-]+):\s*(#[0-9A-Fa-f]{6})"))
                declared[m.Groups[1].Value] = m.Groups[2].Value.ToUpperInvariant();
            return declared;
        }

        static string Block(string css, string selector)
        {
            var start = css.IndexOf(selector, StringComparison.Ordinal);
            if (start < 0) return string.Empty;
            var open = css.IndexOf('{', start);
            var close = open < 0 ? -1 : css.IndexOf('}', open);
            return open < 0 || close < 0 ? string.Empty : css[open..close];
        }

        var light = Declared(Block(css, ":root {"));
        var dark = Declared(Block(css, ":root[data-theme=\"dark\"]"));
        if (dark.Count == 0) dark = Declared(Block(css, "prefers-color-scheme: dark"));

        Check.True(light.Count >= 6, $"tokens.css declares {light.Count} colour tokens for light");
        Check.True(dark.Count >= 6,
            dark.Count >= 6
                ? $"and {dark.Count} for dark"
                : "and no dark palette - the document describes one the browser cannot render");

        // The document's table: | `--folio-x` | `#LIGHT` ... | `#DARK` | role |
        var rows = Regex.Matches(doc, @"\|\s*`(--folio-[a-z-]+)`\s*\|\s*`(#[0-9A-Fa-f]{6})`[^|]*\|\s*`(#[0-9A-Fa-f]{6})`");

        Check.True(rows.Count >= 6, $"the design document tabulates {rows.Count} colour tokens");

        var drifted = new List<string>();

        foreach (Match row in rows)
        {
            var token = row.Groups[1].Value;
            var docLight = row.Groups[2].Value.ToUpperInvariant();
            var docDark = row.Groups[3].Value.ToUpperInvariant();

            if (!light.TryGetValue(token, out var cssLight))
                drifted.Add($"{token} is in the document and not in tokens.css");
            else if (cssLight != docLight)
                drifted.Add($"{token} light: document says {docLight}, the browser renders {cssLight}");

            if (dark.TryGetValue(token, out var cssDark) && cssDark != docDark)
                drifted.Add($"{token} dark: document says {docDark}, the browser renders {cssDark}");
        }

        Check.True(drifted.Count == 0,
            drifted.Count == 0
                ? "and every value in it is the value the stylesheet declares"
                : "the design document and the stylesheet disagree - the browser wins, fix the "
                  + "document: " + string.Join("; ", drifted));
    }

}
