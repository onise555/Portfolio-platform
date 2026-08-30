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

        // Table-per-hierarchy is gone with the three subtypes. What replaced it is asserted
        // instead: one entity type, no discriminator, and the projection tables that carry the
        // filtering the discriminator column used to do.
        var work = db.Model.FindEntityType(typeof(WorkItem))!;

        Check.True(work.GetDerivedTypes().Any() == false,
            "WorkItem has no derived types: an item is one thing with many facets");
        Check.True(work.FindDiscriminatorProperty() is null,
            "no discriminator column survives the removal of the hierarchy");
        Check.True(work.GetProperties().Any(p => p.GetColumnName() == "FacetsJson"),
            "facets are stored on the work item");
        Check.True(work.GetProperties().Any(p => p.GetColumnName() == "DisciplinesJson"),
            "disciplines are stored on the work item");

        var projections = new[]
        {
            "WorkItemFacets", "WorkItemDisciplines", "WorkItemTags",
            "WorkItemTechnologies", "WorkItemTools"
        };
        var mapped = db.Model.GetEntityTypes().Select(e => e.GetTableName()).ToHashSet();
        var absent = projections.Where(t => !mapped.Contains(t)).ToList();
        Check.True(absent.Count == 0,
            absent.Count == 0
                ? "all five projection tables are mapped"
                : $"these projection tables are not mapped - {string.Join(", ", absent)}");

        return Task.CompletedTask;
    }
}
