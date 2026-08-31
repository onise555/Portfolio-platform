using Folio.Infrastructure.Persistence;
using Folio.TestKit;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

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

        var options = new DbContextOptionsBuilder<FolioDbContext>().UseSqlite(connection).Options;
        await using var db = new FolioDbContext(options);

        var declared = db.Database.GetMigrations().ToList();
        Check.True(declared.Count > 0,
            $"migrations exist ({declared.Count} declared) rather than the schema being built from the model");

        await db.Database.MigrateAsync();

        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        Check.True(applied.Count == declared.Count,
            $"every declared migration applies to an empty database ({applied.Count}/{declared.Count})");

        // The check that catches the real failure: a property added to the model and never
        // migrated. EF answers this by diffing the model against the last migration's snapshot.
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        Check.True(pending.Count == 0,
            pending.Count == 0
                ? "the model and the migrations agree"
                : $"the model has drifted from the migrations - pending: {string.Join(", ", pending)}");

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
            command.CommandText =
                $"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '{table}'";
            var exists = Convert.ToInt64(await command.ExecuteScalarAsync()) == 1;

            Check.True(exists, $"the migration creates {table}");
        }

        // A migrated database is a working one, not just a shaped one. The concurrency stamp is
        // named explicitly because it is a shadow property: nothing in the domain declares it, it
        // is added centrally to every aggregate root, and a migration that quietly dropped it
        // would leave every optimistic-concurrency check passing against a column that is gone.
        var writable = await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO Disciplines (Id, Name, Slug, \"Order\", ConcurrencyStamp) "
            + "VALUES (X'00', 'Storyboard', 'storyboard', 0, X'01')");
        Check.True(writable == 1, "a migrated database accepts a write");

        await using var stamped = connection.CreateCommand();
        stamped.CommandText =
            "SELECT COUNT(*) FROM pragma_table_info('WorkItems') WHERE name = 'ConcurrencyStamp'";
        Check.True(Convert.ToInt64(await stamped.ExecuteScalarAsync()) == 1,
            "the shadow concurrency stamp reached the migration, not only the model");
    }
}
