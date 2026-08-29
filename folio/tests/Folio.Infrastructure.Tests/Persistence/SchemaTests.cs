using Folio.Domain.Work;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

public static class SchemaTests
{
    public static Task Run(SqliteHarness harness)
    {
        Check.Section("Schema");

        using var db = harness.NewContext();

        var tables = db.Model.GetEntityTypes().Select(t => t.GetTableName()).Distinct().ToList();
        Check.True(tables.Contains("Portfolios") && tables.Contains("WorkItems") && tables.Contains("Outbox"),
            $"schema created ({tables.Count} tables)");

        // Table-per-hierarchy: every concrete work type shares one table. Asserting the
        // shared table is stronger than asserting a discriminator exists, because it is
        // the behaviour the queries depend on.
        var workTables = new[] { typeof(SoftwareProject), typeof(MediaProduction), typeof(DesignWork) }
            .Select(t => db.Model.FindEntityType(t)!.GetTableName())
            .Distinct()
            .ToList();
        Check.True(workTables is ["WorkItems"],
            $"all work item types share the WorkItems table (TPH) — found [{string.Join(", ", workTables)}]");

        var discriminator = db.Model.FindEntityType(typeof(WorkItem))!
            .GetProperties()
            .Any(p => p.Name == nameof(WorkItem.Kind));
        Check.True(discriminator, "the Kind property backs the discriminator column");

        return Task.CompletedTask;
    }
}
