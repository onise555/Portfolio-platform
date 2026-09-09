using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;
using Folio.Api.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Folio.Infrastructure.Caching;
using Folio.Infrastructure.Media;
using Folio.Infrastructure.Notifications;
using Folio.Infrastructure.Passkeys;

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
        Backfills();
        UpToDate();
        IndexKeysFitSqlServer();
        Preflight();
    }

    /// <summary>
    /// No index key is wider than SQL Server will accept.
    ///
    /// <para>SQL Server refuses a non-clustered index key over 900 bytes, and refuses it at
    /// creation rather than at insert - so the migration itself will not apply. SQLite has no such
    /// limit, the entire suite runs on SQLite, and the schema every other test sees is built from
    /// the model rather than from a migration. A unique index over a portfolio id and an
    /// <c>nvarchar(2048)</c> URL is 4,112 bytes: it applied cleanly here and would have stopped the
    /// first deploy dead, with nothing in two and a half thousand checks having an opinion. That
    /// gap is the whole subject of ADR-19.</para>
    ///
    /// <para>Measured from the model rather than by reading the migration text, so an index that is
    /// too wide fails the moment it is configured rather than the moment somebody remembers to
    /// scaffold a migration from it.</para>
    /// </summary>
    private static void IndexKeysFitSqlServer()
    {
        Check.Section("Migrations / every index key fits the provider that deploys");

        const int limit = 900;

        var previous = Environment.GetEnvironmentVariable("FOLIO_PROVIDER");
        Environment.SetEnvironmentVariable("FOLIO_PROVIDER", "SqlServer");

        try
        {
            using var context = new FolioDbContextFactory().CreateDbContext(Array.Empty<string>());

            var oversized = new List<string>();
            var measured = 0;

            foreach (var entity in context.GetService<IDesignTimeModel>().Model.GetEntityTypes())
            {
                foreach (var index in entity.GetIndexes())
                {
                    measured++;

                    var width = index.Properties.Sum(Width);

                    if (width > limit)
                        oversized.Add($"{entity.GetTableName()}."
                                      + string.Join("+", index.Properties.Select(p => p.Name))
                                      + $" is {width} bytes"
                                      + (index.IsUnique ? " (unique)" : string.Empty));
                }
            }

            Check.True(measured > 10, $"{measured} index(es) were measured against SQL Server's limit");

            Check.True(oversized.Count == 0,
                oversized.Count == 0
                    ? $"every index key is within SQL Server's {limit}-byte limit"
                    : $"these index keys exceed SQL Server's {limit} bytes, so the migration that "
                      + "creates them will not apply - and nothing else here can see it, because "
                      + "the suite runs on SQLite: " + string.Join("; ", oversized));
        }
        finally
        {
            Environment.SetEnvironmentVariable("FOLIO_PROVIDER", previous);
        }
    }

    /// <summary>
    /// How many bytes one column contributes to an index key, read off the store type the provider
    /// chose. Anything unrecognised counts as over the limit rather than as zero: a silent zero is
    /// how a check like this stops seeing the column that breaks it.
    /// </summary>
    private static int Width(IProperty property)
    {
        var type = property.GetColumnType()?.ToLowerInvariant() ?? string.Empty;

        if (type.Contains("(max)", StringComparison.Ordinal)) return int.MaxValue / 2;

        var size = Regex.Match(type, @"\((\d+)\)");
        var n = size.Success ? int.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture) : 0;

        if (type.StartsWith("nvarchar", StringComparison.Ordinal)
            || type.StartsWith("nchar", StringComparison.Ordinal)) return n * 2;

        if (type.StartsWith("varchar", StringComparison.Ordinal)
            || type.StartsWith("char", StringComparison.Ordinal)
            || type.StartsWith("varbinary", StringComparison.Ordinal)
            || type.StartsWith("binary", StringComparison.Ordinal)) return n;

        return type switch
        {
            "uniqueidentifier" => 16,
            "bit" or "tinyint" => 1,
            "smallint" => 2,
            "int" or "real" => 4,
            "bigint" or "float" or "datetime" or "money" => 8,
            "date" => 3,
            "time" => 5,
            "datetime2" => 8,
            "datetimeoffset" => 10,
            "decimal" or "numeric" => 17,
            _ => int.MaxValue / 2,
        };
    }

    /// <summary>
    /// Whether the migrations describe the model as it is now, for both providers.
    ///
    /// <para>This is <c>dotnet ef migrations has-pending-model-changes</c>, run automatically.
    /// Without it, adding a column to the model and forgetting the migration leaves every test in
    /// this repository green - the SQLite harness builds its schema from the model, so the new
    /// column is simply there - and the deploy meets a database that does not have it.</para>
    ///
    /// <para>Both providers, because a model change needs two migrations and it is the second one
    /// that gets forgotten. The SQL Server model is built without connecting to anything: EF
    /// builds a model from the provider's conventions, and only executing against it needs a
    /// server.</para>
    /// </summary>
    private static void UpToDate()
    {
        Check.Section("Migrations / the migrations describe the model that exists");

        foreach (var (provider, migrationsAssembly) in new[]
        {
            ("Sqlite", FolioDbContextFactory.SqliteMigrations),
            ("SqlServer", FolioDbContextFactory.SqlServerMigrations),
        })
        {
            var previous = Environment.GetEnvironmentVariable("FOLIO_PROVIDER");
            Environment.SetEnvironmentVariable("FOLIO_PROVIDER", provider);

            try
            {
                // Through the design-time factory the tooling itself uses, rather than a second
                // description of the same options - two ways of building the context is two things
                // to keep in step, and the one that drifts is the one nothing runs.
                using var context = new FolioDbContextFactory().CreateDbContext(Array.Empty<string>());

                var snapshotType = Assembly.Load(migrationsAssembly).GetTypes()
                    .FirstOrDefault(t => typeof(ModelSnapshot).IsAssignableFrom(t) && !t.IsAbstract);

                if (snapshotType is null)
                {
                    Check.True(false, $"{migrationsAssembly} contains a model snapshot");
                    continue;
                }

                var snapshot = (ModelSnapshot)Activator.CreateInstance(snapshotType)!;

                var snapshotModel = snapshot.Model;
                if (snapshotModel is IMutableModel mutable) snapshotModel = mutable.FinalizeModel();
                snapshotModel = context.GetService<IModelRuntimeInitializer>()
                    .Initialize(snapshotModel, designTime: true, validationLogger: null);

                var differ = context.GetService<IMigrationsModelDiffer>();

                var differences = differ.HasDifferences(
                    snapshotModel.GetRelationalModel(),
                    context.GetService<IDesignTimeModel>().Model.GetRelationalModel());

                Check.True(!differences,
                    !differences
                        ? $"{provider}: the migrations are up to date with the model"
                        : $"{provider}: the model has changed since the last migration in "
                          + $"{migrationsAssembly}. Every suite here still passes, because the "
                          + "harness builds its schema from the model - the deploy is where this "
                          + $"is discovered. Run: FOLIO_PROVIDER={provider} dotnet ef migrations "
                          + $"add <Name> --project src/{migrationsAssembly} "
                          + "--startup-project src/Folio.Api");
            }
            finally
            {
                Environment.SetEnvironmentVariable("FOLIO_PROVIDER", previous);
            }
        }
    }

    /// <summary>
    /// The startup preflight, run against configuration shaped like a first deploy.
    ///
    /// <para>Every settings class in this application binds silently, and several defaults are
    /// correct on a laptop and wrong on a server without producing an error - a passkey bound to
    /// <c>localhost</c>, a CORS policy that allows a developer's laptop and refuses the deployed
    /// frontend, forwarded headers ignored so the whole internet shares one rate-limit bucket.
    /// None of those raises anything. They are discovered by a person who cannot sign in.</para>
    ///
    /// <para>Asserted in both directions, because a check that only ever sees a good configuration
    /// is a check that would pass if it did nothing: the defaults must be refused, and a filled-in
    /// configuration must be accepted.</para>
    /// </summary>
    private static void Preflight()
    {
        Check.Section("Startup / the defaults that are wrong on a server are refused");

        var refused = Fails(new Dictionary<string, string?>());

        Check.True(refused is not null,
            refused is not null
                ? "an unconfigured production start is refused rather than served"
                : "the defaults were accepted - a passkey bound to localhost, CORS allowing a "
                  + "laptop, and forwarded headers ignored, all without an error");

        foreach (var expected in new[]
        {
            "Passkeys:ServerDomain", "Passkeys:Origins", "Cors:Origins",
            "ForwardedHeaders:KnownProxies",
        })
        {
            Check.True(refused?.Contains(expected, StringComparison.Ordinal) == true,
                refused?.Contains(expected, StringComparison.Ordinal) == true
                    ? $"and it names {expected}"
                    : $"{expected} was not reported, so that one still deploys silently");
        }

        // Every fault at once. Reporting the first would cost one deploy per mistake, and these
        // are exactly the settings somebody fills in for the first time under time pressure.
        Check.True(refused?.Contains("4 configuration fault(s)", StringComparison.Ordinal) == true,
            refused?.Contains("4 configuration fault(s)", StringComparison.Ordinal) == true
                ? "reporting all of them in one refusal rather than one per restart"
                : $"the refusal did not report every fault together: {refused}");

        // And the other direction. Without this the check above would pass against a preflight
        // that refused every configuration there is.
        var accepted = Fails(new Dictionary<string, string?>
        {
            ["Passkeys:ServerDomain"] = "folio.example",
            ["Passkeys:Origins:0"] = "https://folio.example",
            ["Cors:Origins:0"] = "https://folio.example",
            ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.1",
        });

        Check.True(accepted is null,
            accepted is null
                ? "while a configuration that answers all four starts"
                : $"a filled-in configuration was refused anyway: {accepted}");

        // The diagnostics header is a separate fault: it is off by default, so it can only be
        // turned on deliberately - and it reports internal query counts to anyone asking for a page.
        var leaky = Fails(new Dictionary<string, string?>
        {
            ["Passkeys:ServerDomain"] = "folio.example",
            ["Passkeys:Origins:0"] = "https://folio.example",
            ["Cors:Origins:0"] = "https://folio.example",
            ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.1",
            ["Diagnostics:ExposeQueryCount"] = "true",
        });

        Check.True(leaky?.Contains("ExposeQueryCount", StringComparison.Ordinal) == true,
            leaky?.Contains("ExposeQueryCount", StringComparison.Ordinal) == true
                ? "and the query-count header cannot be left on in production"
                : "the diagnostics header was allowed in production");
    }

    /// <summary>
    /// Runs the preflight against one configuration in a Production environment and returns the
    /// refusal, or null when it started. The whole application is built, so this exercises the
    /// same options binding a deploy does rather than a copy of it.
    /// </summary>
    private static string? Fails(Dictionary<string, string?> settings)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production,
        });

        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.Configure<PasskeyOptions>(builder.Configuration.GetSection("Passkeys"));
        builder.Services.Configure<MediaStorageOptions>(builder.Configuration.GetSection("Media"));
        builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
        builder.Services.Configure<TelegramOptions>(builder.Configuration.GetSection("Telegram"));
        builder.Services.Configure<CacheOptions>(builder.Configuration.GetSection("Cache"));

        using var app = builder.Build();

        try
        {
            StartupPreflight.Verify(app);
            return null;
        }
        catch (InvalidOperationException e)
        {
            return e.Message;
        }
    }

    private static void Backfills()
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
