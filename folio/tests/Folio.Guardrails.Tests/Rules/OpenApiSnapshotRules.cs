using Microsoft.Extensions.DependencyInjection;
using System.Text;
using System.Text.Json;
using Folio.TestKit;

namespace Folio.Guardrails;

/// <summary>
/// The published contract, held against a committed copy of itself.
///
/// <para>ARCHITECTURE 15's pyramid lists an OpenAPI snapshot and marks it missing. It is the one
/// level that catches a class of mistake nothing else here can: a change that is perfectly valid,
/// compiles, passes every test, and breaks callers. Renaming a route, dropping a response code,
/// changing a parameter from required to optional - none of those fail anything today, and all of
/// them are what a version number is supposed to be for.</para>
///
/// <para><b>What is snapshotted, and what deliberately is not.</b> Method, path, and the set of
/// response status codes. Not summaries, not descriptions, not schema bodies. A snapshot that
/// churns on every reworded sentence gets re-approved without being read, and a snapshot nobody
/// reads is worse than none: it converts a real diff into a keystroke. What is kept is the part
/// a client actually binds to.</para>
///
/// <para>The file is a normal reviewable artifact. When the diff is intended, the fix is to
/// re-approve it in the same commit as the change - which is what makes the change visible in
/// review rather than only in production.</para>
/// </summary>
public static class OpenApiSnapshotRules
{
    private const string SnapshotPath = "docs/api-surface.txt";

    public static async Task Run(FolioAppFactory app)
    {
        Check.Section("OpenAPI / the published contract has not moved");

        var client = app.CreateClient();
        var response = await client.GetAsync("/swagger/v1/swagger.json");

        if (!response.IsSuccessStatusCode)
        {
            Check.True(false, $"the OpenAPI document is served ({(int)response.StatusCode})");
            return;
        }

        var document = await response.Content.ReadAsStringAsync();
        var surface = Surface(document);
        Check.True(surface.Count > 100, $"the document describes {surface.Count} operations");

        EveryOperationSaysWhatItReturns(document);

        var root = RepositoryRoot();
        if (root is null)
        {
            Check.True(false, "the repository root was located so the snapshot can be read");
            return;
        }

        EveryPublicFieldHasAHome(document, root);

        var file = Path.Combine(root, SnapshotPath);
        var current = string.Join('\n', surface);

        // First run writes the file rather than failing. A guardrail that cannot be adopted
        // without hand-authoring its own baseline tends not to get adopted.
        if (!File.Exists(file))
        {
            // Except on CI, where the same behaviour would be the failure it exists to prevent:
            // a fresh checkout of a repository where the snapshot was never committed would write
            // it, skip, and report success on every run forever. A check that cannot fail is not a
            // check, and this one would look exactly like a passing one.
            if (Environment.GetEnvironmentVariable("CI") is { Length: > 0 })
            {
                Check.True(false,
                    $"{SnapshotPath} is missing from the checkout. It is the baseline this check "
                    + "compares against, so without it the check silently passes; commit it.");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, current + '\n', new UTF8Encoding(false));
            Check.True(true, $"SKIPPED: wrote the first snapshot to {SnapshotPath} ({surface.Count} operations)");
            return;
        }

        var recorded = (await File.ReadAllTextAsync(file)).Replace("\r\n", "\n").Trim('\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();

        var added = surface.Except(recorded, StringComparer.Ordinal).ToList();
        var removed = recorded.Except(surface, StringComparer.Ordinal).ToList();

        // Removals are reported first and separately. Adding an operation cannot break a caller;
        // removing or renaming one is the whole reason this exists.
        Check.True(removed.Count == 0,
            removed.Count == 0
                ? "no operation was removed or renamed"
                : $"these operations are gone from the contract - a caller bound to them breaks: "
                  + Summarise(removed));

        Check.True(added.Count == 0,
            added.Count == 0
                ? "no operation was added without the snapshot being re-approved"
                : $"these operations are new; re-approve {SnapshotPath} in the same commit: "
                  + Summarise(added));
    }

    /// <summary>
    /// Method, path and response codes, sorted. Everything a client binds to and nothing that
    /// changes when somebody improves a sentence.
    /// </summary>
    private static List<string> Surface(string document)
    {
        using var json = JsonDocument.Parse(document);

        if (!json.RootElement.TryGetProperty("paths", out var paths)) return [];

        var lines = new List<string>();

        foreach (var path in paths.EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                var method = operation.Name.ToUpperInvariant();
                if (method is not ("GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD")) continue;

                var codes = operation.Value.TryGetProperty("responses", out var responses)
                    ? responses.EnumerateObject().Select(r => r.Name)
                        .OrderBy(c => c, StringComparer.Ordinal).ToList()
                    : new List<string>();

                lines.Add($"{method} {path.Name} -> {string.Join(",", codes)}");
            }
        }

        lines.Sort(StringComparer.Ordinal);
        return lines;
    }

    private static string Summarise(List<string> lines) =>
        string.Join("; ", lines.Take(6)) + (lines.Count > 6 ? $" (+{lines.Count - 6} more)" : "");

    private static string? RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !directory.EnumerateFiles("Folio.sln").Any())
            directory = directory.Parent;

        return directory?.Parent?.FullName;
    }

    /// <summary>
    /// Endpoints nothing can drive from this suite, and why. Anything else that goes untouched
    /// fails the run.
    ///
    /// <para>These three need a real authenticator. WebAuthn completion is a signed attestation
    /// from hardware or a platform keystore; there is nothing to sign with here, and a stub that
    /// accepted an unsigned one would be worse than no test - it would assert that the check this
    /// endpoint exists to perform can be skipped.</para>
    /// </summary>
    private static readonly Dictionary<string, string> Undrivable = new(StringComparer.Ordinal)
    {
        ["CompletePasskeyRegistration"] =
            "Needs a signed WebAuthn attestation from a real authenticator.",
        ["CompletePasskeyAuthentication"] =
            "Needs a signed assertion; the same reason, on the way back in.",
        ["RemovePasskey"] =
            "Needs a registered passkey, which needs the two above.",
    };

    /// <summary>
    /// Every endpoint is driven end to end, or is declared undrivable with a reason.
    ///
    /// <para>This began as a number reported for honesty: the suite was executing 30 of 186
    /// operations, and 2000 assertions said how much was asserted rather than how much was
    /// reached. Seven defects came out of closing that gap, and every one of them was invisible to
    /// a handler test - a framework refusing to read a request, a database refusing to store one,
    /// a query that could not be translated, a redirect nothing consulted, a delete that answered
    /// 500, a cascade that left rows behind, an id the API never handed out.</para>
    ///
    /// <para>So it is a rule now rather than a number. A new endpoint that nothing calls fails
    /// here on the day it is written, which is the only day it is cheap to fix. Adding a name to
    /// the list above is possible and deliberately uncomfortable: it needs a reason that survives
    /// being read aloud.</para>
    /// </summary>
    public static void ReportCoverage(FolioAppFactory app)
    {
        Check.Section("OpenAPI / every endpoint is driven, or says why not");

        var declared = app.Services
            .GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>()
            .Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Select(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IEndpointNameMetadata>()?.EndpointName)
            .Where(n => !string.IsNullOrEmpty(n))
            .Select(n => n!)
            .ToHashSet(StringComparer.Ordinal);

        var executed = EndpointRecorder.Executed.ToHashSet(StringComparer.Ordinal);
        var reached = declared.Intersect(executed, StringComparer.Ordinal).Count();

        Check.True(declared.Count > 100, $"the endpoint table names {declared.Count} operations");
        Check.True(true,
            $"the suite executed {reached} of them "
            + $"({100 * reached / Math.Max(1, declared.Count)}%)");

        var untouched = declared
            .Where(n => !executed.Contains(n) && !Undrivable.ContainsKey(n))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Check.True(untouched.Count == 0,
            untouched.Count == 0
                ? "and every one it did not is on the list of things that need an authenticator"
                : "these endpoints were never called by any test - " + string.Join(", ", untouched));

        // An allowance for an endpoint that no longer exists reads as considered when it is only
        // stale, and one for an endpoint the suite now drives is a claim that has stopped being
        // true.
        var stale = Undrivable.Keys
            .Where(n => !declared.Contains(n) || executed.Contains(n))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Check.True(stale.Count == 0,
            stale.Count == 0
                ? "and no allowance outlived what it was written for"
                : $"these allowances are out of date - {string.Join(", ", stale)}");
    }

    /// <summary>
    /// Operations whose success answer genuinely has no shape to declare, and why.
    /// </summary>
    private static readonly Dictionary<string, string> Shapeless = new(StringComparer.Ordinal)
    {
    };

    /// <summary>
    /// Every operation declares what it returns on success.
    ///
    /// <para>The document described 197 operations and the success body of none of them. Every
    /// error shape was there - <c>WithFolioProblems</c> declares ProblemDetails for 400, 404, 409
    /// and 500 - and every request body, because those are bound from a type. The answers were
    /// not, because every handler returns <c>IResult</c> and the type is erased on the way out.</para>
    ///
    /// <para>What that cost is on the other side of the wire. A client cannot be generated from a
    /// contract that does not say what comes back, so the front end's models were hand-written -
    /// and hand-written is how <c>/api/v1</c> went missing from its base path and every request it
    /// ever made answered 404. The snapshot rule above guards the <em>names</em> of 197 operations
    /// in a document that describes none of their answers; this is the half it could not see.</para>
    ///
    /// <para>Declared is the test. <c>Produces&lt;T&gt;</c> writes a schema; <c>Produces(status)</c>
    /// writes a body-less entry, which is the whole truth about a 202 or a 204. What the document
    /// had before was neither - no success entry at all, only the failures.</para>
    /// </summary>
    private static void EveryOperationSaysWhatItReturns(string document)
    {
        Check.Section("OpenAPI / every operation says what it returns");

        using var doc = System.Text.Json.JsonDocument.Parse(document);

        var silent = new List<string>();
        var total = 0;

        foreach (var path in doc.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var op in path.Value.EnumerateObject())
            {
                if (op.Name is not ("get" or "post" or "put" or "delete" or "patch")) continue;

                total++;

                var id = op.Value.TryGetProperty("operationId", out var oid) ? oid.GetString() ?? "" : "";
                var label = $"{op.Name.ToUpperInvariant()} {path.Name}";

                if (Shapeless.ContainsKey(id)) continue;

                var described = false;

                if (op.Value.TryGetProperty("responses", out var responses))
                {
                    foreach (var status in responses.EnumerateObject())
                    {
                        if (!status.Name.StartsWith('2')) continue;

                        // A declared success is a described one. Produces<T> puts a schema under
                        // content; Produces(status) puts nothing there, and nothing is a complete
                        // description of a body-less 202 or 204. What the document had before was
                        // neither: no 2xx entry at all, only the ProblemDetails for the failures.
                        described = true;
                        break;
                    }
                }

                if (!described) silent.Add(label);
            }
        }

        Check.True(silent.Count == 0,
            silent.Count == 0
                ? $"all {total} operations declare their success response, so a client can be "
                  + "generated from the contract rather than transcribed from the code"
                : $"{silent.Count} of {total} operation(s) do not say what they return - a client "
                  + "has to be written by reading the C#, and that is how /api/v1 went missing: "
                  + string.Join(", ", silent.Take(8))
                  + (silent.Count > 8 ? $" (+{silent.Count - 8} more)" : ""));

        var stale = Shapeless.Keys.Where(k => !document.Contains($"\"{k}\"", StringComparison.Ordinal)).ToList();
        Check.True(stale.Count == 0,
            stale.Count == 0
                ? "and no allowance names an operation that no longer exists"
                : "these allowances name operations that are gone: " + string.Join(", ", stale));
    }

    private const string CoveragePath = "docs/FIELD-COVERAGE.md";

    /// <summary>
    /// Every field a visitor can receive has a component that shows it, or a stated reason not to.
    ///
    /// <para>FRONTEND-DESIGN §18 control 1. The mock-up that preceded the frontend showed about
    /// twenty-five fields of the four hundred and forty-seven the public routes return, and
    /// nothing said so: a page can be handsome and complete-looking while ignoring the
    /// certificates, the education, the languages and every facet of every work item. This walks
    /// the response schema of every public GET, collects each leaf property, and requires
    /// FIELD-COVERAGE.md to name it - as a component, a spec the hosts apply, a head tag, or
    /// mechanics with a reason. Both directions: a field the contract gained and the document did
    /// not fails, and so does a row naming a field the contract no longer has.</para>
    ///
    /// <para>What this cannot yet check is that the named component really reads the field; that
    /// is the second half, added as the components exist, and it reads the templates.</para>
    /// </summary>
    private static void EveryPublicFieldHasAHome(string document, string root)
    {
        Check.Section("OpenAPI / every public field has a home");

        using var doc = JsonDocument.Parse(document);
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");

        var fields = new SortedSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);

        void Walk(string? name, JsonElement schema)
        {
            if (schema.TryGetProperty("$ref", out var r))
            {
                var target = r.GetString()!.Split('/')[^1];
                if (!visited.Add(target)) return;
                Walk(target, schemas.GetProperty(target));
                return;
            }

            if (schema.TryGetProperty("allOf", out var all))
            {
                foreach (var part in all.EnumerateArray()) Walk(name, part);
                return;
            }

            if (schema.TryGetProperty("type", out var t) && t.GetString() == "array")
            {
                Walk(name, schema.GetProperty("items"));
                return;
            }

            if (name is null || !schema.TryGetProperty("properties", out var props)) return;

            foreach (var prop in props.EnumerateObject())
            {
                fields.Add($"{name}.{prop.Name}");
                Walk(name, prop.Value);
            }
        }

        var routes = 0;
        foreach (var path in doc.RootElement.GetProperty("paths").EnumerateObject())
        {
            if (!path.Name.StartsWith("/api/v1/public", StringComparison.Ordinal)) continue;
            if (!path.Value.TryGetProperty("get", out var get)) continue;
            routes++;

            foreach (var status in get.GetProperty("responses").EnumerateObject())
            {
                if (!status.Name.StartsWith('2')) continue;
                if (!status.Value.TryGetProperty("content", out var content)) continue;
                foreach (var media in content.EnumerateObject())
                    Walk(null, media.Value.GetProperty("schema"));
            }
        }

        Check.True(routes >= 20 && fields.Count >= 400,
            $"{routes} public GET routes reach {visited.Count} schemas and {fields.Count} fields");

        var file = Path.Combine(root, CoveragePath);
        if (!File.Exists(file))
        {
            Check.True(false, $"{CoveragePath} exists - it is the map this check reads");
            return;
        }

        // | `Schema` | `a`, `b` | where |
        var row = new System.Text.RegularExpressions.Regex(
            @"^\|\s*`(?<schema>\w+)`\s*\|(?<fields>[^|]+)\|(?<where>[^|]*)\|\s*$");
        var named = new Dictionary<string, string>(StringComparer.Ordinal);
        var twice = new List<string>();
        var unexplained = new List<string>();

        foreach (var line in File.ReadLines(file))
        {
            var m = row.Match(line);
            if (!m.Success) continue;

            var where = m.Groups["where"].Value.Trim();
            if (where.Length == 0) unexplained.Add(m.Groups["schema"].Value);

            foreach (System.Text.RegularExpressions.Match f in
                     System.Text.RegularExpressions.Regex.Matches(m.Groups["fields"].Value, @"`(\w+)`"))
            {
                var key = $"{m.Groups["schema"].Value}.{f.Groups[1].Value}";
                if (!named.TryAdd(key, where)) twice.Add(key);
            }
        }

        var homeless = fields.Where(f => !named.ContainsKey(f)).ToList();
        var stale = named.Keys.Where(k => !fields.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();

        Check.True(homeless.Count == 0,
            homeless.Count == 0
                ? $"all {fields.Count} fields the public routes return are placed by {CoveragePath}"
                : $"{homeless.Count} field(s) the contract returns have no home in {CoveragePath} - "
                  + "a visitor will never see them, and nothing would say so: "
                  + string.Join(", ", homeless.Take(10)) + (homeless.Count > 10 ? $" (+{homeless.Count - 10} more)" : ""));

        Check.True(stale.Count == 0,
            stale.Count == 0
                ? "and no row places a field the contract no longer has"
                : $"{stale.Count} row(s) name fields that are gone from the contract: " + string.Join(", ", stale.Take(10)));

        Check.True(twice.Count == 0,
            twice.Count == 0
                ? "and no field is placed twice"
                : "placed twice, so nobody knows which row is true: " + string.Join(", ", twice.Take(10)));

        Check.True(unexplained.Count == 0,
            unexplained.Count == 0
                ? "and every row says where"
                : "rows with an empty destination: " + string.Join(", ", unexplained.Distinct()));

        // The headline number is part of the document's claim; a stale one is the mock-up's
        // mistake again in a different place.
        var text = File.ReadAllText(file);
        Check.True(text.Contains($"**{fields.Count} fields**", StringComparison.Ordinal),
            $"the document's headline count says {fields.Count}");
    }

    /// <summary>
    /// What the contract calls required, the server sends.
    ///
    /// <para>The generated client believes the contract: a property marked required becomes a
    /// field a component may read without a guard. The first version of the nullability filter
    /// marked every property whose type was another schema as required, because a bare
    /// <c>$ref</c> cannot say otherwise - so <c>SectionDto.layout</c>, which the server leaves
    /// out whenever the owner set no layout, was promised and never sent, and the first
    /// component to read a section refused to compile. This reads the public routes as a
    /// visitor and walks each body against its schema: a required property absent from the
    /// JSON is the contract lying, and it is reported by schema, field and route.</para>
    ///
    /// <para>The routes are read against the data the HTTP walkthrough has built, which is why
    /// it is called from there. The sample is what exists then; a property that only ever
    /// appears on data nobody wrote is not something a walk can vouch for, and this does not
    /// claim to.</para>
    /// </summary>
    internal static async Task RequiredMeansPresent(FolioAppFactory app)
    {
        Check.Section("OpenAPI / what the contract calls required, the server sends");

        // Called from the HTTP walkthrough while its data is at its richest - a published case
        // study with facets, blocks and an og:image, a profile with certificates and an avatar -
        // and before that walkthrough deletes the portfolio at its end.
        var document = await app.CreateClient().GetStringAsync("/swagger/v1/swagger.json");
        using var doc = JsonDocument.Parse(document);
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");
        var paths = doc.RootElement.GetProperty("paths");

        var visitor = app.CreateClient();
        const string slug = "system-probe";

        // The addresses, discovered from the lists so the sample is whatever the suite created.
        var routes = new List<string>
        {
            $"/api/v1/public/portfolios/{slug}",
            $"/api/v1/public/portfolios/{slug}/work",
            $"/api/v1/public/portfolios/{slug}/work/cursor",
            $"/api/v1/public/portfolios/{slug}/feedback",
            $"/api/v1/public/portfolios/{slug}/pages",
            $"/api/v1/public/portfolios/{slug}/threads",
            $"/api/v1/public/portfolios/{slug}/awards",
            $"/api/v1/public/portfolios/{slug}/cv",
            $"/api/v1/public/portfolios/{slug}/search?q=sub",
            "/api/v1/public/vocabulary",
            "/api/v1/public/architecture",
        };

        var refused = new List<string>();

        async Task<JsonElement?> Read(string route)
        {
            var response = await visitor.GetAsync(route);
            if (!response.IsSuccessStatusCode)
            {
                refused.Add($"{route.Split('?')[0]} -> {(int)response.StatusCode}");
                return null;
            }
            var body = await response.Content.ReadAsStringAsync();
            return JsonDocument.Parse(body).RootElement.Clone();
        }

        var work = await Read($"/api/v1/public/portfolios/{slug}/work");
        var firstWork = work?.GetProperty("items").EnumerateArray().Select(w => w.GetProperty("slug").GetString()).FirstOrDefault();
        if (firstWork is not null)
        {
            routes.Add($"/api/v1/public/portfolios/{slug}/work/{firstWork}");
            routes.Add($"/api/v1/public/portfolios/{slug}/work/{firstWork}/related");
            routes.Add($"/api/v1/public/portfolios/{slug}/work/{firstWork}/panels");
            routes.Add($"/api/v1/public/portfolios/{slug}/work/{firstWork}/systems");
            routes.Add($"/api/v1/public/portfolios/{slug}/work/{firstWork}/play");
        }

        var pages = await Read($"/api/v1/public/portfolios/{slug}/pages");
        var firstPage = pages?.EnumerateArray().Select(p => p.GetProperty("slug").GetString()).FirstOrDefault();
        if (firstPage is not null) routes.Add($"/api/v1/public/portfolios/{slug}/pages/{firstPage}");

        var threads = await Read($"/api/v1/public/portfolios/{slug}/threads");
        var firstThread = threads?.EnumerateArray().Select(t => t.GetProperty("slug").GetString()).FirstOrDefault();
        if (firstThread is not null) routes.Add($"/api/v1/public/portfolios/{slug}/threads/{firstThread}");

        // The schema for a route: the 200 response's content schema, found by template.
        // The schema for a route: the 200 response's content schema, found by template. The
        // most literal template wins, so /work/cursor is the cursor route and not /work/{slug}.
        JsonElement? SchemaFor(string route)
        {
            var segments = route.Split('?')[0].Split('/');
            JsonElement? best = null;
            var bestLiterals = -1;

            foreach (var entry in paths.EnumerateObject())
            {
                var template = entry.Name.Split('/');
                if (template.Length != segments.Length) continue;

                var literals = 0;
                var matches = true;
                for (var k = 0; k < template.Length && matches; k++)
                {
                    if (template[k].StartsWith('{')) continue;
                    matches = template[k] == segments[k];
                    literals++;
                }
                if (!matches || literals <= bestLiterals) continue;

                if (!entry.Value.TryGetProperty("get", out var get)) continue;
                if (!get.GetProperty("responses").TryGetProperty("200", out var ok)) continue;
                if (!ok.TryGetProperty("content", out var content)) continue;
                foreach (var media in content.EnumerateObject())
                {
                    if (!media.Value.TryGetProperty("schema", out var schema)) continue;
                    best = schema;
                    bestLiterals = literals;
                    break;
                }
            }
            return best;
        }

        var missing = new SortedSet<string>(StringComparer.Ordinal);
        var walked = 0;

        void Walk(JsonElement schema, JsonElement value, string where, string route)
        {
            if (schema.TryGetProperty("$ref", out var r))
            {
                var name = r.GetString()!.Split('/')[^1];
                Walk(schemas.GetProperty(name), value, name, route);
                return;
            }

            if (schema.TryGetProperty("allOf", out var all))
            {
                foreach (var part in all.EnumerateArray()) Walk(part, value, where, route);
                return;
            }

            if (value.ValueKind == JsonValueKind.Null) return;

            if (schema.TryGetProperty("type", out var t) && t.GetString() == "array")
            {
                if (value.ValueKind != JsonValueKind.Array) return;
                var items = schema.GetProperty("items");
                foreach (var element in value.EnumerateArray()) Walk(items, element, where, route);
                return;
            }

            if (value.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("properties", out var props)) return;
            walked++;

            if (schema.TryGetProperty("required", out var required))
                foreach (var name in required.EnumerateArray())
                    if (!value.TryGetProperty(name.GetString()!, out _))
                        missing.Add($"{where}.{name.GetString()} (absent on {route.Split('?')[0]})");

            foreach (var prop in props.EnumerateObject())
                if (value.TryGetProperty(prop.Name, out var child))
                    Walk(prop.Value, child, where, route);
        }

        var read = 0;
        foreach (var route in routes)
        {
            var body = await Read(route);
            var schema = SchemaFor(route);
            if (body is null || schema is null) continue;
            read++;
            Walk(schema.Value, body.Value, "?", route);
        }

        Check.True(read >= 12 && walked >= 40,
            $"{read} public routes read as a visitor, {walked} objects walked against their schema"
            + (refused.Count > 0 ? " - refused: " + string.Join(", ", refused.Distinct().Take(8)) : ""));

        Check.True(missing.Count == 0,
            missing.Count == 0
                ? "every property the contract calls required was present in what the server sent"
                : $"{missing.Count} required propert(ies) the server left out - the contract promises "
                  + "what it does not send, and a generated client reads them without a guard: "
                  + string.Join("; ", missing.Take(12)) + (missing.Count > 12 ? $" (+{missing.Count - 12} more)" : ""));
    }
}
