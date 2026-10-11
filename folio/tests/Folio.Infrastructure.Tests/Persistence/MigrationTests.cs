using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The migrations build the same schema the model describes, and they run.
///
/// <para>Every other test in this suite runs against <c>EnsureCreated</c>, which builds the schema
/// straight from the model. That is convenient and it means none of them would notice if the
/// migrations were absent, stale, or broken - the suite would stay green while the thing that
/// actually creates the production database rotted.</para>
///
/// <para>So this one applies the migrations to an empty database instead, and then asks EF whether
/// the model has drifted from them. A field added without a migration is the single most likely
/// way this repository breaks a deployment, and it is silent everywhere else.</para>
/// </summary>
public static class MigrationTests
{
    public static async Task Run()
    {
        Check.Section("Migrations / the schema the deploy will actually build");

        await using var connection = new SqliteConnection("Filename=:memory:");
        await connection.OpenAsync();

        // Names its migrations assembly, as every caller must now that each provider has its
        // own set. Without it EF looks in the context's own assembly, finds nothing, and this
        // suite reports zero migrations rather than a drift.
        var options = new DbContextOptionsBuilder<FolioDbContext>()
            .UseSqlite(connection, o => o.MigrationsAssembly(FolioDbContextFactory.SqliteMigrations))
            .Options;
        await using var db = new FolioDbContext(options);

        var declared = db.Database.GetMigrations().ToList();
        Check.True(declared.Count > 0,
            $"migrations exist ({declared.Count} declared) rather than the schema being built from the model");

        await db.Database.MigrateAsync();

        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        Check.True(applied.Count == declared.Count,
            $"every declared migration applies to an empty database ({applied.Count}/{declared.Count})");

        // The check that catches the real failure: a property or an index added to the model and
        // never migrated.
        //
        // GetPendingMigrations does NOT answer this - it lists migrations not yet applied, which
        // after MigrateAsync is always none. It was used here first and reported agreement while
        // a unique index existed in the model and in no migration. What actually answers it is
        // the differ the tooling itself uses: the current model against the last snapshot.
        var differ = db.GetService<IMigrationsModelDiffer>();
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot;
        var processor = db.GetService<IModelRuntimeInitializer>();

        var last = snapshot is null
            ? null
            : processor.Initialize(((IMutableModel)snapshot.Model).FinalizeModel(), designTime: true);

        var drift = differ.GetDifferences(last?.GetRelationalModel(), db.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        Check.True(drift.Count == 0,
            drift.Count == 0
                ? "the model and the migrations agree"
                : $"the model has drifted from the migrations by {drift.Count} operation(s) - "
                  + "run 'dotnet ef migrations add' before deploying");

        // The tables the newest work depends on. Named explicitly rather than counted, because a
        // count passes for the wrong reason as soon as anything else is added.
        foreach (var table in new[]
                 {
                     "WorkItems", "WorkItemFacets", "WorkItemDisciplines", "WorkItemTags",
                     "WorkItemTechnologies", "WorkItemTools", "Disciplines", "Threads",
                     "ContentSnapshots"
                 })
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name";
            var name = command.CreateParameter();
            name.ParameterName = "$name";
            name.Value = table;
            command.Parameters.Add(name);
            var exists = Convert.ToInt64(await command.ExecuteScalarAsync()) == 1;

            Check.True(exists, $"the migration creates {table}");
        }

        // A migrated database is a working one, not just a shaped one. The concurrency stamp is
        // named explicitly because it is a shadow property: nothing in the domain declares it, it
        // is added centrally to every aggregate root, and a migration that quietly dropped it
        // would leave every optimistic-concurrency check passing against a column that is gone.
        // All three shadow columns are supplied, because all three are NOT NULL in the schema.
        // Writing without them is what this row is for: if a central shadow property stopped
        // reaching the migration, this insert would start failing on the column that vanished.
        var writable = await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO Disciplines (Id, Name, Slug, \"Order\", ConcurrencyStamp, CreatedAtUtc, UpdatedAtUtc) "
            + "VALUES (X'00', 'Storyboard', 'storyboard', 0, X'01', 0, 0)");
        Check.True(writable == 1, "a migrated database accepts a write");

        // The two timestamps are shadow properties added in the same central loop as the
        // concurrency stamp, so a migration that missed them would leave every aggregate unable
        // to say when it was written - and nothing in the domain would notice, because nothing in
        // the domain declares them.
        foreach (var column in new[] { "CreatedAtUtc", "UpdatedAtUtc", "ConcurrencyStamp" })
        {
            await using var probe = connection.CreateCommand();
            probe.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Portfolios') WHERE name = $name";
            var name = probe.CreateParameter();
            name.ParameterName = "$name";
            name.Value = column;
            probe.Parameters.Add(name);
            Check.True(Convert.ToInt64(await probe.ExecuteScalarAsync()) == 1,
                $"the migration carries the central shadow column {column}");
        }

        await using var stamped = connection.CreateCommand();
        stamped.CommandText =
            "SELECT COUNT(*) FROM pragma_table_info('WorkItems') WHERE name = 'ConcurrencyStamp'";
        Check.True(Convert.ToInt64(await stamped.ExecuteScalarAsync()) == 1,
            "the shadow concurrency stamp reached the migration, not only the model");
    }
}
